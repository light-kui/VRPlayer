import cv2
import numpy as np
import subprocess
import json
import os
from ultralytics import YOLO

try:
    import mediapipe as mp
    HAS_MEDIAPIPE = True
except ImportError:
    HAS_MEDIAPIPE = False

FFPROBE_PATH = r"D:\msys64\ucrt64\bin\ffprobe.exe"
COMPUTE_DEVICE = "cpu"

# COCO 生物类别: 0=人, 14~23=鸟/猫/狗/马/羊/牛/象/熊/斑马/长颈鹿
LIVING_CLASS_IDS = {0, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23}
CLASS_NAMES_CN = {
    0: "人体", 14: "鸟类", 15: "猫", 16: "狗", 17: "马",
    18: "羊", 19: "牛", 20: "大象", 21: "熊", 22: "斑马", 23: "长颈鹿"
}


def init_models():
    """初始化并返回 YOLO 实例分割模型与 MediaPipe 人脸关键点检测器"""
    print("[Analyzer] 正在加载 YOLO11x-seg 实例分割模型...")
    seg_model = YOLO("yolo11x-seg.pt")

    face_landmarker = None
    if HAS_MEDIAPIPE:
        model_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "face_landmarker.task")
        if os.path.exists(model_path):
            try:
                from mediapipe.tasks import python as mp_python
                from mediapipe.tasks.python import vision
                base_opts = mp_python.BaseOptions(model_asset_path=model_path)
                opts = vision.FaceLandmarkerOptions(
                    base_options=base_opts,
                    num_faces=1,
                    min_face_detection_confidence=0.45
                )
                face_landmarker = vision.FaceLandmarker.create_from_options(opts)
            except Exception as e:
                print(f"[Analyzer] FaceLandmarker 初始化跳过: {e}")

    return seg_model, face_landmarker


def probe_video_stream(video_path: str) -> dict:
    """调用 ffprobe 提取视频流基础编码、色彩空间与原生 VR 标签"""
    ffprobe_bin = FFPROBE_PATH if os.path.exists(FFPROBE_PATH) else "ffprobe"
    cmd = [
        ffprobe_bin, "-v", "quiet", "-print_format", "json",
        "-show_format", "-show_streams", video_path
    ]
    info = {
        "codec": "unknown",
        "bitDepth": 8,
        "colorTransfer": "",
        "isHDR": False,
        "sideDataStr": ""
    }
    try:
        res = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8")
        meta = json.loads(res.stdout)
        for s in meta.get("streams", []):
            if s.get("codec_type") == "video":
                info["codec"] = s.get("codec_name", "unknown")
                pix_fmt = s.get("pix_fmt", "")
                info["bitDepth"] = 10 if "10" in pix_fmt else 8
                ct = s.get("color_transfer", "")
                info["colorTransfer"] = ct
                info["isHDR"] = ct in ("smpte2084", "arib-std-b67")
                if s.get("side_data_list"):
                    info["sideDataStr"] = json.dumps(s.get("side_data_list"))
                break
    except Exception as e:
        print(f"[Analyzer] ffprobe 读取异常: {e}")
    return info


def detect_living_mask(seg_model, img_bgr: np.ndarray, eye_w: int, eye_h: int):
    """抠出画面中的人体或动物像素掩码，返回 (mask, is_hit, best_box, labels)"""
    res_list = seg_model.predict(img_bgr, device=COMPUTE_DEVICE, verbose=False, conf=0.20, retina_masks=True)
    mask = np.zeros((eye_h, eye_w), dtype=np.uint8)
    hit = False
    best_box = None
    max_area = 0
    labels = set()

    for r in res_list:
        if r.masks is not None and r.boxes is not None:
            m_data = r.masks.data.cpu().numpy()
            for i, box in enumerate(r.boxes):
                cid = int(box.cls[0].item())
                if cid in LIVING_CLASS_IDS:
                    hit = True
                    labels.add(CLASS_NAMES_CN.get(cid, "生物"))
                    m = (m_data[i] > 0.5).astype(np.uint8) * 255
                    if m.shape[:2] != (eye_h, eye_w):
                        m = cv2.resize(m, (eye_w, eye_h), interpolation=cv2.INTER_NEAREST)
                    mask = cv2.bitwise_or(mask, m)

                    x1, y1, x2, y2 = map(int, box.xyxy[0].tolist())
                    area = (x2 - x1) * (y2 - y1)
                    if area > max_area:
                        max_area = area
                        best_box = (max(0, x1), max(0, y1), min(eye_w, x2), min(eye_h, y2))

    if hit:
        mask = cv2.erode(mask, np.ones((5, 5), np.uint8), iterations=1)
    else:
        mask[int(eye_h * 0.3):int(eye_h * 0.7), int(eye_w * 0.3):int(eye_w * 0.7)] = 255

    return mask, hit, best_box, labels


def measure_face_alignment(face_landmarker, left_img: np.ndarray, right_img: np.ndarray, box_l: tuple, eye_w: int):
    """利用 MediaPipe 提取双目瞳孔连线倾角差 (Roll) 与高低眼垂直差 (dy)"""
    if face_landmarker is None or box_l is None:
        return None

    bx1, by1, bx2, by2 = box_l
    rx1 = max(0, bx1 - int(eye_w * 0.12))
    rx2 = min(eye_w, bx2 + int(eye_w * 0.12))

    def _get_eye_info(crop):
        if crop.size == 0:
            return None
        rgb = cv2.cvtColor(crop, cv2.COLOR_BGR2RGB)
        mp_img = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)
        res = face_landmarker.detect(mp_img)
        if not res.face_landmarks:
            return None
        h, w = crop.shape[:2]
        lm = res.face_landmarks[0]
        lx, ly = (lm[33].x + lm[133].x) * 0.5 * w, (lm[33].y + lm[133].y) * 0.5 * h
        rx, ry = (lm[362].x + lm[263].x) * 0.5 * w, (lm[362].y + lm[263].y) * 0.5 * h
        if abs(rx - lx) < 5:
            return None
        return float(np.degrees(np.arctan2(ry - ly, rx - lx))), (ly + ry) * 0.5

    info_l = _get_eye_info(left_img[by1:by2, bx1:bx2])
    info_r = _get_eye_info(right_img[by1:by2, rx1:rx2])
    if info_l is None or info_r is None:
        return None

    roll_diff = info_l[0] - info_r[0]
    dy_px = (by1 + info_l[1]) - (by1 + info_r[1])
    return roll_diff, dy_px


def measure_optical_flow_stereo(dis_flow, gray_l: np.ndarray, gray_r: np.ndarray, mask_l: np.ndarray, eye_w: int, eye_h: int):
    """在生物掩码内计算亚像素光流视差，返回 (dx_erp_list, dy_list, contour_roll)"""
    x_scale = float(eye_h) / float(eye_w)
    scale = 1.0 if eye_w <= 1280 else (1280.0 / eye_w)
    if scale < 1.0:
        fw, fh = int(eye_w * scale), int(eye_h * scale)
        gl_s = cv2.resize(gray_l, (fw, fh), interpolation=cv2.INTER_AREA)
        gr_s = cv2.resize(gray_r, (fw, fh), interpolation=cv2.INTER_AREA)
        m_s = cv2.resize(mask_l, (fw, fh), interpolation=cv2.INTER_NEAREST)
    else:
        gl_s, gr_s, m_s = gray_l, gray_r, mask_l

    flow = dis_flow.calc(gl_s, gr_s, None)
    ys, xs = np.where(m_s > 0)
    if len(xs) <= 100:
        return [], [], None

    step = max(1, len(xs) // 3000)
    xs_sub, ys_sub = xs[::step], ys[::step]
    dxs = -flow[ys_sub, xs_sub, 0] / scale
    dys = -flow[ys_sub, xs_sub, 1] / scale

    valid = (np.abs(dxs) < eye_w * 0.15) & (np.abs(dys) < eye_h * 0.04)
    if np.sum(valid) <= 50:
        return [], [], None

    v_xs, v_ys = xs_sub[valid] / scale, ys_sub[valid] / scale
    v_dxs, v_dys = dxs[valid], dys[valid]

    roll_deg = None
    pts_l = np.column_stack([v_xs, v_ys]).astype(np.float32)
    pts_r = np.column_stack([v_xs - v_dxs, v_ys - v_dys]).astype(np.float32)
    M_sub, _ = cv2.estimateAffinePartial2D(pts_r, pts_l, method=cv2.RANSAC, ransacReprojThreshold=3.0)
    if M_sub is not None:
        roll_deg = float(np.degrees(np.arctan2(M_sub[1, 0], M_sub[0, 0])))

    return (v_dxs * x_scale).tolist(), v_dys.tolist(), roll_deg


def evaluate_visual_features(left_img: np.ndarray, gray_l: np.ndarray, eye_w: int, eye_h: int) -> dict:
    """单帧亮度、暗部占比、饱和度及鱼眼圆弧黑边评分（兼容全圆鱼眼与上下裁切鱼眼）"""
    hsv_l = cv2.cvtColor(left_img, cv2.COLOR_BGR2HSV)
    yy, xx = np.ogrid[:eye_h, :eye_w]
    dist = np.sqrt(((xx - eye_w * 0.5) / (eye_w * 0.5)) ** 2 + ((yy - eye_h * 0.5) / (eye_h * 0.5)) ** 2)

    # 检测四角超外围圆弧区 (dist > 1.15)，兼容上下顶边但左右带弧形黑边的裁切鱼眼
    corner_arc = gray_l[dist > 1.15]
    inner_ring = gray_l[(dist > 0.65) & (dist < 0.85)]

    fisheye_score = 0.0
    if corner_arc.size > 0 and inner_ring.size > 0:
        if np.mean(corner_arc < 15) > 0.80 and np.mean(inner_ring > 25) > 0.35:
            fisheye_score = 1.0

    return {
        "luma": float(np.mean(gray_l)),
        "sat": float(np.mean(hsv_l[:, :, 1])),
        "darkRatio": float(np.mean(gray_l < 40)),
        "fisheyeScore": fisheye_score
    }


def build_recommendations(stream_info: dict, width: int, height: int, eye_w: int, eye_h: int,
                          stereo_mode: str, stats: dict) -> dict:
    """步骤6：汇总统计指标"""
    warnings = []

    # 分屏模式映射 -> _StereoMode (0=Mono, 1=SBS, 2=TB)
    if stereo_mode == "SBS":
        shader_stereo_mode = 1.0
    elif stereo_mode == "TB":
        shader_stereo_mode = 2.0
    else:
        shader_stereo_mode = 0.0

    # 投影与球幕模式映射 -> _IsFlatScreen / _ViewAngle / _ProjectionType
    is_fisheye = (np.mean(stats["fisheye"]) > 0.6) if stats["fisheye"] else False
    if stereo_mode == "Mono":
        shader_is_flat = 1.0
        shader_view_angle = 0.0
        shader_proj_type = 0.0
    elif is_fisheye:
        shader_is_flat = 0.0
        shader_view_angle = 0.0
        shader_proj_type = 3.0
    else:
        shader_is_flat = 0.0
        shader_view_angle = 1.0 if (eye_w / float(eye_h)) >= 1.6 else 0.0
        shader_proj_type = 0.0

    # 3D 立体视差与对齐 -> _StereoOffset / _VerticalOffset / _RollOffset
    rec_stereo_offset = 0.0
    est_ipd_mm = 63.0
    if stats["dx_erp"]:
        dx_arr = np.array(stats["dx_erp"])
        p10, p50, p90 = np.percentile(dx_arr, [10, 50, 90])
        span_deg = max(0.1, ((p90 - p10) / eye_h) * 180.0)
        est_ipd_mm = float(np.clip(63.0 * (span_deg / 1.5), 40.0, 110.0))
        raw_offset = (p50 / eye_h) * 0.45
        rec_stereo_offset = round(float(np.clip(raw_offset, -0.035, 0.035)), 4)
        if abs(rec_stereo_offset) > 0.012:
            warnings.append(f"主体距离较近或基线偏宽，已推荐视差补偿 ({rec_stereo_offset:+.4f})")

    rec_vertical_offset = 0.0
    if stats["dy"]:
        med_dy = float(np.median(stats["dy"]))
        if abs(med_dy / eye_h) > 0.002:
            rec_vertical_offset = round(float(np.clip(-med_dy / eye_h, -0.05, 0.05)), 4)
            warnings.append(f"检测到高低眼垂直偏差 ({med_dy:+.1f}px)")

    rec_roll_offset = 0.0
    raw_roll = 0.0
    if stats["face_roll"]:
        raw_roll = float(np.median(stats["face_roll"]))
    elif stats["contour_roll"]:
        raw_roll = float(np.median(stats["contour_roll"]))
    if 0.8 < abs(raw_roll) < 3.5:
        rec_roll_offset = round(float(np.clip(-raw_roll * 0.6, -2.5, 2.5)), 2)
        warnings.append(f"检测到双目旋转倾角 ({raw_roll:+.2f}°)")

    # 锐度与单眼虚焦 -> _Sharpness (0.0 ~ 1.0)
    rec_sharpness = 0.0
    if stats["sharp_l"] and stats["sharp_r"]:
        sl, sr = float(np.median(stats["sharp_l"])), float(np.median(stats["sharp_r"]))
        diff_pct = abs(sl - sr) / max(sl, sr, 1e-5) * 100.0
        if diff_pct > 25.0:
            weaker = "左眼" if sl < sr else "右眼"
            warnings.append(f"{weaker}存在明显物理虚焦 (清晰度差异 {diff_pct:.0f}%)")
            rec_sharpness = 0.35
        elif min(sl, sr) < 45.0:
            rec_sharpness = 0.40

    # 画质色彩与曝光 -> _HDRFix / _Brightness(默认1.0) / _Contrast(默认1.0) / _Saturation(默认1.0) / _ShadowBoost(默认0.0)
    avg_luma = float(np.mean(stats["luma"])) if stats["luma"] else 110.0
    avg_sat = float(np.mean(stats["sat"])) if stats["sat"] else 90.0
    dark_ratio = float(np.mean(stats["darkRatio"])) if stats["darkRatio"] else 0.2

    rec_hdr_fix = 0.85 if stream_info["isHDR"] else 0.0
    rec_brightness = 1.0
    rec_contrast = 1.0
    rec_saturation = 1.0
    rec_shadow = 0.0

    if dark_ratio > 0.45 and avg_luma < 75.0:
        rec_shadow = round(float(np.clip((75.0 - avg_luma) / 100.0 + 0.15, 0.0, 0.5)), 2)
        rec_brightness = 1.05
        warnings.append("暗光场景，推荐开启暗部增强")

    if avg_sat < 55.0 and 70.0 < avg_luma < 150.0 and not stream_info["isHDR"]:
        rec_saturation = 1.25
        rec_contrast = 1.12
        warnings.append("疑似 Log 灰片原片，推荐增强饱和度与对比度")

    return {
        "status": "ready",
        "mediaInfo": {
            "resolution": f"{width}x{height}",
            "codec": stream_info["codec"],
            "bitDepth": stream_info["bitDepth"],
            "isHDR": stream_info["isHDR"],
            "detectedSubjects": list(stats["labels"]),
            "estCameraIPD_mm": round(est_ipd_mm, 1),
            "avgLuma": round(avg_luma, 1),
            "avgSaturation": round(avg_sat, 1)
        },
        "recommendedSettings": {
            "_IsFlatScreen": shader_is_flat,
            "_StereoMode": shader_stereo_mode,
            "_ViewAngle": shader_view_angle,
            "_ProjectionType": shader_proj_type,
            "_FisheyeFOV": 180.0,
            "_StereoOffset": rec_stereo_offset,
            "_VerticalOffset": rec_vertical_offset,
            "_RollOffset": rec_roll_offset,
            "_HDRFix": rec_hdr_fix,
            "_Sharpness": rec_sharpness,
            "_Brightness": rec_brightness,
            "_Contrast": rec_contrast,
            "_Saturation": rec_saturation,
            "_ShadowBoost": rec_shadow
        },
        "warnings": warnings
    }


def analyze_video_pipeline(video_path: str, seg_model, face_landmarker, sample_frames: int = 8, debug: bool = False) -> dict:
    """串联执行流探测、多帧主体提取、光流视差、画质评估与配置生成"""
    stream_info = probe_video_stream(video_path)
    cap = cv2.VideoCapture(video_path)
    total_frames = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
    width = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
    height = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
    if total_frames <= 0 or width <= 0:
        cap.release()
        return {"status": "error", "message": "无法解码视频"}

    aspect = width / float(height)
    if "top and bottom" in stream_info["sideDataStr"].lower() or aspect < 1.1:
        stereo_mode, eye_w, eye_h = "TB", width, height // 2
    elif "side by side" in stream_info["sideDataStr"].lower() or aspect >= 1.7:
        stereo_mode, eye_w, eye_h = "SBS", width // 2, height
    else:
        stereo_mode, eye_w, eye_h = "Mono", width, height

    debug_dir = None
    if debug:
        debug_dir = os.path.join(os.path.dirname(os.path.abspath(video_path)), "debug_frames")
        os.makedirs(debug_dir, exist_ok=True)

    dis_flow = cv2.DISOpticalFlow_create(cv2.DISOPTICAL_FLOW_PRESET_MEDIUM)
    stats = {
        "dx_erp": [], "dy": [], "face_roll": [], "contour_roll": [],
        "sharp_l": [], "sharp_r": [], "luma": [], "sat": [],
        "darkRatio": [], "fisheye": [], "labels": set()
    }

    for idx in np.linspace(int(total_frames * 0.12), int(total_frames * 0.88), sample_frames, dtype=int):
        cap.set(cv2.CAP_PROP_POS_FRAMES, idx)
        ret, frame = cap.read()
        if not ret:
            continue

        if stereo_mode == "SBS":
            left_img, right_img = frame[:, :eye_w], frame[:, eye_w:]
        elif stereo_mode == "TB":
            left_img, right_img = frame[:eye_h, :], frame[eye_h:, :]
        else:
            left_img, right_img = frame, None

        gray_l = cv2.cvtColor(left_img, cv2.COLOR_BGR2GRAY)
        vf = evaluate_visual_features(left_img, gray_l, eye_w, eye_h)
        for k in ("luma", "sat", "darkRatio"):
            stats[k].append(vf[k])
        stats["fisheye"].append(vf["fisheyeScore"])

        mask_l, hit_l, box_l, labels_l = detect_living_mask(seg_model, left_img, eye_w, eye_h)
        stats["labels"].update(labels_l)

        if right_img is not None:
            gray_r = cv2.cvtColor(right_img, cv2.COLOR_BGR2GRAY)
            mask_r, hit_r, _, labels_r = detect_living_mask(seg_model, right_img, eye_w, eye_h)
            stats["labels"].update(labels_r)

            face_res = measure_face_alignment(face_landmarker, left_img, right_img, box_l, eye_w)
            if face_res is not None:
                stats["face_roll"].append(face_res[0])
                stats["dy"].append(face_res[1])

            dx_list, dy_list, c_roll = measure_optical_flow_stereo(dis_flow, gray_l, gray_r, mask_l, eye_w, eye_h)
            stats["dx_erp"].extend(dx_list)
            if face_res is None:
                stats["dy"].extend(dy_list)
            if c_roll is not None:
                stats["contour_roll"].append(c_roll)

            if np.sum(mask_l > 0) > 500 and np.sum(mask_r > 0) > 500:
                stats["sharp_l"].append(float(np.var(np.abs(cv2.Laplacian(gray_l, cv2.CV_64F))[mask_l > 0])))
                stats["sharp_r"].append(float(np.var(np.abs(cv2.Laplacian(gray_r, cv2.CV_64F))[mask_r > 0])))

            if debug and debug_dir is not None:
                vis_l, vis_r = left_img.copy(), right_img.copy()
                cv2.drawContours(vis_l, cv2.findContours(mask_l, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)[0], -1, (0, 255, 0) if hit_l else (0, 165, 255), 3)
                cv2.drawContours(vis_r, cv2.findContours(mask_r, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)[0], -1, (0, 255, 255) if hit_r else (0, 165, 255), 3)
                combined = cv2.resize(np.hstack([vis_l, vis_r]), (eye_w, eye_h // 2), interpolation=cv2.INTER_AREA)
                cv2.imwrite(os.path.join(debug_dir, f"frame_{idx:06d}.jpg"), combined, [cv2.IMWRITE_JPEG_QUALITY, 90])
    cap.release()
    return build_recommendations(stream_info, width, height, eye_w, eye_h, stereo_mode, stats)

