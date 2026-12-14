import json
import os
import queue
import threading
import urllib.parse
import requests
from typing import Optional, Dict, Any
from http.server import ThreadingHTTPServer
from RangeHTTPServer import RangeRequestHandler
from vr_analyzer import init_models, analyze_video_pipeline

ROOT_DIR = r"Z:\vr"
CONFIG_DIR = os.path.join(ROOT_DIR, "config")
HOST = "0.0.0.0"
PORT = 8080
API_PATH = "/api/playlist"
CONFIG_API_PATH = "/api/config"

VIDEO_EXTS = {".mp4", ".webm", ".mkv", ".mov", ".avi", ".ts"}
video_list = []

analysis_queue = queue.Queue()
queued_files = set()
queue_lock = threading.Lock()


def get_config_filepath(video_filename: str) -> str:
    base_name = os.path.splitext(video_filename)[0]
    return os.path.join(CONFIG_DIR, f"{base_name}.json")


def load_playback_config(video_filename: str) -> dict:
    cfg_path = get_config_filepath(video_filename)
    if os.path.exists(cfg_path):
        try:
            with open(cfg_path, "r", encoding="utf-8") as f:
                full_data = json.load(f)
                if full_data.get("status") == "ready" and "recommendedSettings" in full_data:
                    result = {"status": "ready"}
                    result.update(full_data["recommendedSettings"])
                    return result
                return {"status": full_data.get("status", "error")}
        except Exception:
            pass
    return {"status": "analyzing"}


def enqueue_missing_videos():
    """扫描目录，将尚未生成配置文件的本地视频加入后台队列"""
    os.makedirs(CONFIG_DIR, exist_ok=True)
    if not os.path.exists(ROOT_DIR):
        return

    for name in os.listdir(ROOT_DIR):
        full_path = os.path.join(ROOT_DIR, name)
        if not os.path.isfile(full_path):
            continue
        if os.path.splitext(name)[1].lower() not in VIDEO_EXTS:
            continue

        cfg_path = get_config_filepath(name)
        if not os.path.exists(cfg_path):
            with queue_lock:
                if name not in queued_files:
                    queued_files.add(name)
                    analysis_queue.put(name)
                    print(f"[Queue] 已加入后台自动检测队列: {name}")


def background_analysis_worker():
    """后台常驻单线程分析：按顺序逐个分析，本地保存完整明细，默认不输出调试图片"""
    seg_model, face_landmarker = init_models()
    while True:
        video_name = analysis_queue.get()
        try:
            video_path = os.path.join(ROOT_DIR, video_name)
            cfg_path = get_config_filepath(video_name)
            if os.path.exists(video_path) and not os.path.exists(cfg_path):
                print(f"[Worker] 开始分析本地视频: {video_name} ...")
                full_result = analyze_video_pipeline(
                    video_path, seg_model, face_landmarker, sample_frames=8, debug=False
                )
                with open(cfg_path, "w", encoding="utf-8") as f:
                    json.dump(full_result, f, ensure_ascii=False, indent=2)
                print(f"[Worker] 分析完成，完整报告已保存至: {cfg_path}")
        except Exception as e:
            print(f"[Worker] 分析视频 {video_name} 出错: {e}")
        finally:
            with queue_lock:
                queued_files.discard(video_name)
            analysis_queue.task_done()


class FileHandler(RangeRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=ROOT_DIR, **kwargs)

    def do_GET(self):
        parsed = urllib.parse.urlparse(self.path)
        if parsed.path == API_PATH:
            self.handle_playlist_api()
        elif parsed.path == CONFIG_API_PATH:
            self.handle_single_config_api(parsed.query)
        else:
            super().do_GET()

    def _send_json(self, data: dict, status: int = 200):
        body = json.dumps(data, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Access-Control-Allow-Origin", "*")
        self.end_headers()
        self.wfile.write(body)

    def handle_playlist_api(self):
        enqueue_missing_videos()
        host = self.headers.get("Host", f"127.0.0.1:{PORT}")
        items = []
        if os.path.exists(ROOT_DIR):
            for name in os.listdir(ROOT_DIR):
                full_path = os.path.join(ROOT_DIR, name)
                if os.path.isfile(full_path) and os.path.splitext(name)[1].lower() in VIDEO_EXTS:
                    items.append({
                        "name": name,
                        "url": f"http://{host}/{urllib.parse.quote(name)}",
                        "config": load_playback_config(name)
                    })

        items.extend(video_list)
        self._send_json({"data": items})

    def handle_single_config_api(self, query_str: str):
        """单独查询接口: GET /api/config?name=xxx"""
        params = urllib.parse.parse_qs(query_str)
        name = params.get("name", [""])[0]
        if not name:
            self._send_json({"status": "error", "message": "缺少 name 参数"}, 400)
            return
        self._send_json(load_playback_config(name))


def create_server():
    os.makedirs(CONFIG_DIR, exist_ok=True)
    worker_thread = threading.Thread(target=background_analysis_worker, daemon=True)
    worker_thread.start()
    enqueue_missing_videos()

    server = ThreadingHTTPServer((HOST, PORT), FileHandler)
    server.allow_reuse_address = True
    print(f"服务已启动: http://192.168.2.100:{PORT}{API_PATH}")
    print(f"单视频配置轮询: http://192.168.2.100:{PORT}{CONFIG_API_PATH}?name=xxx")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\n已停止服务")
        server.server_close()


def main():
    create_server()


if __name__ == "__main__":
    main()
