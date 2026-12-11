import json
import os
import urllib.parse
from http.server import ThreadingHTTPServer
from RangeHTTPServer import RangeRequestHandler

ROOT_DIR = r"Z:\vr" # 服务的文件目录
HOST = "0.0.0.0"
PORT = 8080
API_PATH = "/api/playlist" # url path

class FileHandler(RangeRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=ROOT_DIR, **kwargs)  # 固定共享目录

    def do_GET(self):
        if self.path.split("?", 1)[0] == API_PATH:
            self.handle_api()
        else:
            super().do_GET()

    def handle_api(self):
        host = self.headers.get("Host", "0.0.0.0:%d" % PORT)
        items = []
        for name in os.listdir(ROOT_DIR):
            if os.path.isfile(os.path.join(ROOT_DIR, name)):
                items.append({"name": name,
                              "url": "http://%s/%s" % (host, urllib.parse.quote(name))})

        data = {"data":items}
        body = json.dumps(data, ensure_ascii=False).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Access-Control-Allow-Origin", "*")
        self.end_headers()
        self.wfile.write(body)

def create_server():
    server = ThreadingHTTPServer((HOST, PORT), FileHandler)
    server.allow_reuse_address = True
    print("http://192.168.2.100:%d%s" % (PORT, API_PATH))
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\nstopped")
        server.server_close()

def main():
    create_server()

if __name__ == "__main__":
    main()
