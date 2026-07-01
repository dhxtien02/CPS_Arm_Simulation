using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

[Serializable]
public class ArmSensorData
{
    public float p1;
    public float r1;
    public float p2;
    public float r2;
    public float gy1z;
    public float gy2z;
    public float elbow;

    public bool isRest;
    public string topic;

    public double timestamp;
}

public class UnityTcpReceiver : MonoBehaviour
{
    [Header("TCP Config")]
    public string host = "127.0.0.1";
    public int port = 5005;

    [Header("Latest Data")]
    public ArmSensorData latestData = new ArmSensorData();

    private TcpClient client;
    private StreamReader reader;
    private Thread receiveThread;

    private bool running = false;

    private readonly object dataLock = new object();
    private string latestJsonLine = "";

    void Start()
    {
        StartTcpClient();
    }

    void Update()
    {
        string jsonToParse = "";

        lock (dataLock)
        {
            if (!string.IsNullOrEmpty(latestJsonLine))
            {
                jsonToParse = latestJsonLine;
                latestJsonLine = "";
            }
        }

        if (!string.IsNullOrEmpty(jsonToParse))
        {
            try
            {
                latestData = JsonUtility.FromJson<ArmSensorData>(jsonToParse);

                Debug.Log(
                    $"[TCP DATA] " +
                    $"mode={(latestData.isRest ? "REST" : "RUN")}, " +
                    $"p1={latestData.p1:F2}, r1={latestData.r1:F2}, " +
                    $"p2={latestData.p2:F2}, r2={latestData.r2:F2}, " +
                    $"elbow={latestData.elbow:F2}"
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning("[TCP] JSON parse error: " + e.Message);
                Debug.LogWarning("[TCP] Raw JSON: " + jsonToParse);
            }
        }
    }

    void StartTcpClient()
    {
        running = true;

        receiveThread = new Thread(ReceiveLoop);
        receiveThread.IsBackground = true;
        receiveThread.Start();

        Debug.Log("[TCP] Client thread started");
    }

    void ReceiveLoop()
    {
        try
        {
            Debug.Log("[TCP] Connecting to Python...");

            client = new TcpClient();
            client.Connect(host, port);

            NetworkStream stream = client.GetStream();
            reader = new StreamReader(stream);

            Debug.Log("[TCP] Connected to Python server");

            while (running)
            {
                string line = reader.ReadLine();

                if (line == null)
                {
                    Debug.LogWarning("[TCP] Connection closed by Python");
                    break;
                }

                lock (dataLock)
                {
                    latestJsonLine = line;
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogError("[TCP] Connection error: " + e.Message);
        }
        finally
        {
            CloseConnection();
        }
    }

    void CloseConnection()
    {
        running = false;

        try
        {
            if (reader != null)
            {
                reader.Close();
                reader = null;
            }

            if (client != null)
            {
                client.Close();
                client = null;
            }
        }
        catch
        {
            // Ignore close error
        }

        Debug.Log("[TCP] Client stopped");
    }

    void OnApplicationQuit()
    {
        running = false;
        CloseConnection();

        if (receiveThread != null && receiveThread.IsAlive)
        {
            receiveThread.Abort();
        }
    }
}