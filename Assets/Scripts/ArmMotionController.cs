using UnityEngine;

public class ArmMotionController : MonoBehaviour
{
    [Header("Data Source")]
    public UnityTcpReceiver receiver;

    [Header("Arm Bones")]
    public Transform upperArmBone;   // mixamorig:RightArm
    public Transform forearmBone;    // mixamorig:RightForeArm
    public Transform handBone;       // mixamorig:RightHand, optional

    [Header("REST Pose - Arm Down")]
    public bool lockArmDownDuringRest = true;

    public Vector3 restUpperArmAxis = Vector3.forward;
    public float restUpperArmAngle = -90.0f;

    public Vector3 restForearmAxis = Vector3.forward;
    public float restForearmAngle = 0.0f;

    [Header("Upper Arm Mapping After REST")]
    public Vector3 upperPitchAxis = Vector3.forward;
    public Vector3 upperRollAxis = Vector3.right;
    public float upperPitchMultiplier = 1.0f;
    public float upperRollMultiplier = 1.0f;
    public float maxUpperPitch = 90.0f;
    public float maxUpperRoll = 90.0f;

    [Header("Forearm Mapping After REST")]
    public Vector3 forearmElbowAxis = Vector3.forward;
    public float elbowMultiplier = 1.0f;
    public float maxElbowAngle = 140.0f;

    [Header("Hand Mapping - Optional")]
    public bool useHandRotation = false;
    public Vector3 handRollAxis = Vector3.forward;
    public float handRollMultiplier = 1.0f;
    public float maxHandRoll = 90.0f;

    [Header("Smoothing")]
    public float smoothSpeed = 10.0f;
    public float restPoseSmoothSpeed = 12.0f;

    private Quaternion upperArmOriginalRotation;
    private Quaternion forearmOriginalRotation;
    private Quaternion handOriginalRotation;

    private float zeroP1;
    private float zeroR1;
    private float zeroP2;
    private float zeroR2;
    private float zeroElbow;

    private bool hasOriginalRotation = false;
    private bool wasRest = false;
    private bool hasRestCalibration = false;

    private int restSampleCount = 0;
    private float sumP1 = 0.0f;
    private float sumR1 = 0.0f;
    private float sumP2 = 0.0f;
    private float sumR2 = 0.0f;
    private float sumElbow = 0.0f;

    void Start()
    {
        if (receiver == null)
        {
            receiver = FindObjectOfType<UnityTcpReceiver>();
        }

        SaveOriginalBoneRotation();

        Debug.Log("[ARM] ArmMotionController started");
        Debug.Log("[ARM] During REST, arm will be locked down and sensor zero will be averaged.");
        Debug.Log("[ARM] Press C to manually recalibrate zero using current sensor values.");
    }

    void Update()
    {
        if (receiver == null || receiver.latestData == null)
        {
            return;
        }

        if (!hasOriginalRotation)
        {
            SaveOriginalBoneRotation();
        }

        ArmSensorData data = receiver.latestData;

        if (Input.GetKeyDown(KeyCode.C))
        {
            ManualCalibrateZero(data);
        }

        if (data.isRest)
        {
            ProcessRestCalibration(data);

            if (lockArmDownDuringRest)
            {
                ApplyRestArmDownPose();
            }

            wasRest = true;
            return;
        }

        if (wasRest)
        {
            FinishRestCalibration();
            wasRest = false;
        }

        if (!hasRestCalibration)
        {
            // Trường hợp Unity mở sau khi ESP đã hết REST.
            // Khi đó vẫn cho chạy tạm bằng giá trị hiện tại.
            ManualCalibrateZero(data);
        }

        ApplyArmMotion(data);
    }

    void SaveOriginalBoneRotation()
    {
        if (upperArmBone != null)
        {
            upperArmOriginalRotation = upperArmBone.localRotation;
        }

        if (forearmBone != null)
        {
            forearmOriginalRotation = forearmBone.localRotation;
        }

        if (handBone != null)
        {
            handOriginalRotation = handBone.localRotation;
        }

        hasOriginalRotation = true;
    }

    Quaternion GetRestUpperArmRotation()
    {
        Quaternion restOffset = Quaternion.AngleAxis(
            restUpperArmAngle,
            restUpperArmAxis.normalized
        );

        return upperArmOriginalRotation * restOffset;
    }

    Quaternion GetRestForearmRotation()
    {
        Quaternion restOffset = Quaternion.AngleAxis(
            restForearmAngle,
            restForearmAxis.normalized
        );

        return forearmOriginalRotation * restOffset;
    }

    Quaternion GetRestHandRotation()
    {
        return handOriginalRotation;
    }

    void ApplyRestArmDownPose()
    {
        if (upperArmBone != null)
        {
            Quaternion targetUpper = GetRestUpperArmRotation();

            upperArmBone.localRotation = Quaternion.Slerp(
                upperArmBone.localRotation,
                targetUpper,
                Time.deltaTime * restPoseSmoothSpeed
            );
        }

        if (forearmBone != null)
        {
            Quaternion targetForearm = GetRestForearmRotation();

            forearmBone.localRotation = Quaternion.Slerp(
                forearmBone.localRotation,
                targetForearm,
                Time.deltaTime * restPoseSmoothSpeed
            );
        }

        if (handBone != null)
        {
            Quaternion targetHand = GetRestHandRotation();

            handBone.localRotation = Quaternion.Slerp(
                handBone.localRotation,
                targetHand,
                Time.deltaTime * restPoseSmoothSpeed
            );
        }
    }

    void ProcessRestCalibration(ArmSensorData data)
    {
        if (!wasRest)
        {
            restSampleCount = 0;
            sumP1 = 0.0f;
            sumR1 = 0.0f;
            sumP2 = 0.0f;
            sumR2 = 0.0f;
            sumElbow = 0.0f;

            Debug.Log("[ARM] REST calibration started");
        }

        restSampleCount++;

        sumP1 += data.p1;
        sumR1 += data.r1;
        sumP2 += data.p2;
        sumR2 += data.r2;
        sumElbow += data.elbow;

        zeroP1 = sumP1 / restSampleCount;
        zeroR1 = sumR1 / restSampleCount;
        zeroP2 = sumP2 / restSampleCount;
        zeroR2 = sumR2 / restSampleCount;
        zeroElbow = sumElbow / restSampleCount;

        hasRestCalibration = true;
    }

    void FinishRestCalibration()
    {
        Debug.Log(
            $"[ARM] REST calibration finished. " +
            $"samples={restSampleCount}, " +
            $"zeroP1={zeroP1:F2}, zeroR1={zeroR1:F2}, " +
            $"zeroP2={zeroP2:F2}, zeroR2={zeroR2:F2}, " +
            $"zeroElbow={zeroElbow:F2}"
        );
    }

    void ManualCalibrateZero(ArmSensorData data)
    {
        zeroP1 = data.p1;
        zeroR1 = data.r1;
        zeroP2 = data.p2;
        zeroR2 = data.r2;
        zeroElbow = data.elbow;

        hasRestCalibration = true;

        Debug.Log(
            $"[ARM] Manual calibrated zero. " +
            $"zeroP1={zeroP1:F2}, zeroR1={zeroR1:F2}, " +
            $"zeroP2={zeroP2:F2}, zeroR2={zeroR2:F2}, " +
            $"zeroElbow={zeroElbow:F2}"
        );
    }

    void ApplyArmMotion(ArmSensorData data)
    {
        float upperPitch = Mathf.Clamp(
            (data.p1 - zeroP1) * upperPitchMultiplier,
            -maxUpperPitch,
            maxUpperPitch
        );

        float upperRoll = Mathf.Clamp(
            (data.r1 - zeroR1) * upperRollMultiplier,
            -maxUpperRoll,
            maxUpperRoll
        );

        float elbowAngle = Mathf.Clamp(
            (data.elbow - zeroElbow) * elbowMultiplier,
            -maxElbowAngle,
            maxElbowAngle
        );

        float handRoll = Mathf.Clamp(
            (data.r2 - zeroR2) * handRollMultiplier,
            -maxHandRoll,
            maxHandRoll
        );

        if (upperArmBone != null)
        {
            Quaternion upperOffset =
                Quaternion.AngleAxis(upperPitch, upperPitchAxis.normalized) *
                Quaternion.AngleAxis(upperRoll, upperRollAxis.normalized);

            Quaternion targetUpperRotation = GetRestUpperArmRotation() * upperOffset;

            upperArmBone.localRotation = Quaternion.Slerp(
                upperArmBone.localRotation,
                targetUpperRotation,
                Time.deltaTime * smoothSpeed
            );
        }

        if (forearmBone != null)
        {
            Quaternion forearmOffset =
                Quaternion.AngleAxis(elbowAngle, forearmElbowAxis.normalized);

            Quaternion targetForearmRotation = GetRestForearmRotation() * forearmOffset;

            forearmBone.localRotation = Quaternion.Slerp(
                forearmBone.localRotation,
                targetForearmRotation,
                Time.deltaTime * smoothSpeed
            );
        }

        if (useHandRotation && handBone != null)
        {
            Quaternion handOffset =
                Quaternion.AngleAxis(handRoll, handRollAxis.normalized);

            Quaternion targetHandRotation = GetRestHandRotation() * handOffset;

            handBone.localRotation = Quaternion.Slerp(
                handBone.localRotation,
                targetHandRotation,
                Time.deltaTime * smoothSpeed
            );
        }
    }
}