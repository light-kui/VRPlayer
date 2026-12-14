import sys
import os
import json
from vr_analyzer import init_models, analyze_video_pipeline

def main():
    if len(sys.argv) < 2:
        print("用法: python analyze_vr180.py <你的VR180视频路径> [采样帧数，默认10]")
        return

    video_path = sys.argv[1]
    sample_frames = int(sys.argv[2]) if len(sys.argv) >= 3 else 10

    if not os.path.exists(video_path):
        print(f"错误：文件不存在 -> {video_path}")
        return

    print(f"=== 开始手动调试分析: {os.path.basename(video_path)} (采样 {sample_frames} 帧, 开启对比图输出) ===")
    seg_model, face_landmarker = init_models()

    # debug=True 会在视频同级目录下的 debug_frames/ 保存左右眼轮廓对比图
    result = analyze_video_pipeline(
        video_path=video_path,
        seg_model=seg_model,
        face_landmarker=face_landmarker,
        sample_frames=sample_frames,
        debug=True
    )

    if face_landmarker is not None:
        face_landmarker.close()

    debug_dir = os.path.join(os.path.dirname(os.path.abspath(video_path)), "debug_frames")
    print(f"\n[调试图片] 已保存至: {debug_dir}")
    print(json.dumps(result, ensure_ascii=False, indent=2))

if __name__ == "__main__":
    main()
