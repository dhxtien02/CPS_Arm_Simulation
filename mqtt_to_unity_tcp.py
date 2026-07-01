import json
import socket
import threading
import time
import ssl
import paho.mqtt.client as mqtt


# =========================
# MQTT CONFIG
# =========================
MQTT_SERVER = "l22cd6aa.ala.us-east-1.emqxsl.com"
MQTT_PORT = 8883
MQTT_USER = "emqx_online_test_99ddedf0"

# Điền đúng mật khẩu MQTT giống trong code ESP của bạn
MQTT_PASS = "J260_47=3a79X7072ddZ3fe386f024HF"

MQTT_TOPIC = "esp32/mpu/data"
MQTT_REST_TOPIC = "rest"

# =========================
# TCP CONFIG FOR UNITY
# =========================
TCP_HOST = "127.0.0.1"
TCP_PORT = 5005

clients = []
clients_lock = threading.Lock()

latest_data = {
    "p1": 0.0,
    "r1": 0.0,
    "p2": 0.0,
    "r2": 0.0,
    "gy1z": 0.0,
    "gy2z": 0.0,
    "elbow": 0.0,
    "isRest": False,
    "topic": ""
}

rest_active_until = 0.0


def safe_float(value, default=0.0):
    try:
        return float(value)
    except Exception:
        return default


def normalize_data(payload_text, topic):
    """
    Chuẩn hóa dữ liệu từ ESP trước khi gửi cho Unity.
    Nếu dữ liệu đến từ topic rest, Python đánh dấu isRest = True.
    """
    global latest_data
    global rest_active_until

    raw = json.loads(payload_text)

    now = time.time()

    # ESP gửi topic "rest" liên tục trong 5 giây đầu.
    # Khi nhận được rest, giữ trạng thái rest thêm một khoảng ngắn
    # để các gói esp32/mpu/data xen kẽ cũng được Unity xem là đang rest.
    if topic == MQTT_REST_TOPIC:
        rest_active_until = now + 0.25

    is_rest = now < rest_active_until

    data = {
        "p1": safe_float(raw.get("p1")),
        "r1": safe_float(raw.get("r1")),
        "p2": safe_float(raw.get("p2")),
        "r2": safe_float(raw.get("r2")),
        "gy1z": safe_float(raw.get("gy1z")),
        "gy2z": safe_float(raw.get("gy2z")),
        "elbow": safe_float(raw.get("elbow")),
        "isRest": is_rest,
        "topic": topic,
        "timestamp": now
    }

    latest_data = data
    return data


def send_to_unity_clients(data):
    """
    Gửi một dòng JSON cho tất cả Unity client đang kết nối.
    Unity sẽ đọc theo từng dòng, kết thúc bằng \\n.
    """
    message = json.dumps(data) + "\n"
    message_bytes = message.encode("utf-8")

    disconnected = []

    with clients_lock:
        for client in clients:
            try:
                client.sendall(message_bytes)
            except Exception:
                disconnected.append(client)

        for client in disconnected:
            try:
                client.close()
            except Exception:
                pass

            if client in clients:
                clients.remove(client)

    if disconnected:
        print(f"[TCP] Removed {len(disconnected)} disconnected Unity client(s)")


def on_connect(client, userdata, flags, rc):
    if rc == 0:
        print("[MQTT] Connected successfully")
        client.subscribe(MQTT_TOPIC)
        client.subscribe(MQTT_REST_TOPIC)

        print(f"[MQTT] Subscribed topic: {MQTT_TOPIC}")
        print(f"[MQTT] Subscribed topic: {MQTT_REST_TOPIC}")
    else:
        print(f"[MQTT] Connection failed, rc={rc}")


def on_message(client, userdata, msg):
    try:
        payload_text = msg.payload.decode("utf-8")
        data = normalize_data(payload_text, msg.topic)

        mode = "REST" if data["isRest"] else "RUN"

        print(
            f"[{mode}] "
            f"topic={data['topic']} | "
            f"p1={data['p1']:.2f}, r1={data['r1']:.2f}, "
            f"p2={data['p2']:.2f}, r2={data['r2']:.2f}, "
            f"elbow={data['elbow']:.2f}"
        )

        send_to_unity_clients(data)

    except Exception as e:
        print("[ERROR] Invalid MQTT data:", e)
        print("Payload:", msg.payload)


def start_mqtt_client():
    client = mqtt.Client(client_id="Python_Unity_TCP_Bridge")
    client.username_pw_set(MQTT_USER, MQTT_PASS)

    # MQTT broker của bạn đang dùng port 8883 nên cần TLS
    client.tls_set(cert_reqs=ssl.CERT_NONE)
    client.tls_insecure_set(True)

    client.on_connect = on_connect
    client.on_message = on_message

    print("[MQTT] Connecting...")
    client.connect(MQTT_SERVER, MQTT_PORT, keepalive=60)
    client.loop_forever()


def handle_tcp_client(conn, addr):
    print(f"[TCP] Unity connected: {addr}")

    with clients_lock:
        clients.append(conn)

    # Gửi dữ liệu mới nhất ngay khi Unity vừa kết nối
    try:
        conn.sendall((json.dumps(latest_data) + "\n").encode("utf-8"))
    except Exception:
        pass

    try:
        while True:
            # Không cần nhận dữ liệu từ Unity.
            # Chỉ giữ kết nối sống.
            time.sleep(1)
    except Exception:
        pass
    finally:
        with clients_lock:
            if conn in clients:
                clients.remove(conn)
        try:
            conn.close()
        except Exception:
            pass
        print(f"[TCP] Unity disconnected: {addr}")


def start_tcp_server():
    server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    server.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    server.bind((TCP_HOST, TCP_PORT))
    server.listen(5)

    print(f"[TCP] Waiting for Unity at {TCP_HOST}:{TCP_PORT}")

    while True:
        conn, addr = server.accept()
        thread = threading.Thread(
            target=handle_tcp_client,
            args=(conn, addr),
            daemon=True
        )
        thread.start()


if __name__ == "__main__":
    mqtt_thread = threading.Thread(target=start_mqtt_client, daemon=True)
    mqtt_thread.start()

    start_tcp_server()