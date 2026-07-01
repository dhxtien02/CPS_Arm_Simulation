\# CPS Arm Simulation Unity



Project mô phỏng chuyển động cánh tay trong Unity bằng dữ liệu từ 2 cảm biến MPU6050.



\## Kiến trúc hệ thống



ESP32 đọc dữ liệu từ 2 MPU6050, gửi dữ liệu lên MQTT.  

Python nhận dữ liệu MQTT và gửi sang Unity bằng TCP.  

Unity nhận dữ liệu TCP và điều khiển xương cánh tay của model FBX.



\## Thành phần chính



\- Unity project: mô phỏng cánh tay

\- `mqtt\_to\_unity\_tcp.py`: cầu nối MQTT sang TCP cho Unity

\- Model FBX: nằm trong thư mục `Assets/`

\- Script Unity:

&#x20; - `UnityTcpReceiver.cs`

&#x20; - `ArmMotionController.cs`



\## Cách chạy



1\. Mở project bằng Unity.

2\. Chạy ESP32 để gửi dữ liệu MPU6050 lên MQTT.

3\. Chạy Python:



```bash

python mqtt\_to\_unity\_tcp.py

