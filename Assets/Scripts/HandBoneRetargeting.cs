//using System.Collections.Generic;
//using UnityEngine;
//using HTON.Core;

///// <summary>
///// 通用型手部骨骼重定向 (Universal Hand Bone Retargeting) - Hybrid Reference Ver.
///// 特點：
///// 1. 使用 "Driver-to-Model Offset" 算法，完全相容任何軸向的骨架。
///// 2. 使用 "Hybrid Reference"：拇指用 Normal，四指用 Side，避開 Singularity。
///// 3. 支援 "手動校正模式" (Manual Only)，避免誤觸發。
///// 4. 支援 Auto Align, Auto Scale, Precise Bone Fitting, Sync Finger Positions。
///// </summary>
//public class HandBoneRetargeting : MonoBehaviour
//{
//    [Header("Data Source")]
//    public HTONManager sourceManager;
//    [Tooltip("0 = Right Hand, 1 = Left Hand")]
//    public int handIndex = 0;

//    [Header("Retargeting Settings")]
//    [Tooltip("是否同步手腕的位移？\nTrue: 模型會跟著手移動\nFalse: 模型固定在原地，只轉動關節")]
//    public bool syncRootPosition = false;
//    [Tooltip("是否同步所有手指關節的位移？(會改變手型以完全匹配使用者)")]
//    public bool syncFingerPositions = false;
//    [Tooltip("校正時是否自動將模型吸附到球體位置？")]
//    public bool autoAlignToWrist = false;
//    [Tooltip("校正時是否自動縮放模型尺寸以匹配手的大小？")]
//    public bool autoScaleModel = false;
//    [Tooltip("校正時是否針對「每一節手指」進行長度調整？(會改變模型骨骼 Scale)")]
//    public bool preciseBoneFitting = false;
//    [Tooltip("如果手指動作相反 (張開變握拳)，請勾選此項")]
//    public bool invertAnimation = false;

//    [Tooltip("手腕旋轉參考權重：\n0 = 使用食指+小指平面 (穩定但可能下垂)\n1 = 完全跟隨中指 (精準指向)\n建議值: 0.5 ~ 0.8")]
//    [Range(0f, 1f)]
//    public float middleFingerInfluence = 0.8f;

//    [Tooltip("手動修正整體旋轉 (Euler Angles)")]
//    public Vector3 globalRotationOffset = Vector3.zero;

//    [Tooltip("手動修正手腕的樞軸位置偏移 (解決看起來手腕位置不對的問題)")]
//    public Vector3 wristPivotOffset = Vector3.zero;

//    [Tooltip("【強烈建議勾選】改以「中指根部」作為位移錨點。\n這能讓手掌心看起來更穩定，解決轉動手腕時「甩尾」的問題。")]
//    public bool useMiddleFingerAsAnchor = true;

//    [Tooltip("點擊此處 (在 Play Mode 下勾選) 可重新校正初始位置。")]
//    public bool recalibrate = false;

//    [Header("Calibration Settings")]
//    [Tooltip("自動校正前的等待時間 (秒)，讓濾波器穩定")]
//    public float autoCalibrationDelay = 0.5f;
//    [Tooltip("是否只允許手動校正 (按 Space)？勾選此項將不會自動校正")]
//    public bool manualCalibrationOnly = true;

//    private float stabilityTimer = 0f;

//    [Header("Model Bone References")]
//    public Transform modelRoot;
//    public Transform boneWrist;

//    // --- 手指骨骼參照 ---
//    [Header("Thumb (1-4)")]
//    public Transform thumbCMC; public Transform thumbMCP; public Transform thumbIP; public Transform thumbTip;
//    [Header("Index (5-8)")]
//    public Transform indexMCP; public Transform indexPIP; public Transform indexDIP; public Transform indexTip;
//    [Header("Middle (9-12)")]
//    public Transform middleMCP; public Transform middlePIP; public Transform middleDIP; public Transform middleTip;
//    [Header("Ring (13-16)")]
//    public Transform ringMCP; public Transform ringPIP; public Transform ringDIP; public Transform ringTip;
//    [Header("Pinky (17-20)")]
//    public Transform pinkyMCP; public Transform pinkyPIP; public Transform pinkyDIP; public Transform pinkyTip;

//    [Header("Debug")]
//    public bool showDriverSpheres = false;
//    public float sphereSize = 0.015f;
//    public GameObject customSpherePrefab;

//    // --- 內部運算結構 ---
//    private Transform[] distinctSpheres = new Transform[21];

//    // 骨骼列表：[FingerIndex][BoneIndex]
//    private Transform[][] fingerBonesList;
//    // 對應的 Sphere Index
//    private int[][] fingerSphereIndices;

//    // 關鍵：校正 Offset
//    private Quaternion[] boneRotationOffsets = new Quaternion[21];

//    // Position Sync (Delta Logic)
//    private Vector3 initialModelPos;
//    private Vector3 initialDriverPos;
//    // Anchor Logic
//    private Vector3 initialDriverAnchorPos;

//    private bool isInitialized = false;

//    void Start()
//    {
//        // 1. 建立驅動球體
//        CreateDriverSpheres();

//        // 2. 建立骨骼對照表
//        SetupBoneHierarchy();

//        // 3. 延遲初始化 (在 LateUpdate 處理)
//    }

//    void Update()
//    {
//        // 1. 開啟移動跟隨 + 立即校正 (Movement Sync + Calibrate)
//        if (Input.GetKeyDown(KeyCode.Space))
//        {
//            syncRootPosition = true;
//            recalibrate = true; // 強制觸發一次校正，確保 AutoAlign 生效
//        }

//        // 2. 觸發校正 (Recalibrate)
//        // 右手按 R，左手按 L
//        if (handIndex == 0 && Input.GetKeyDown(KeyCode.R))
//        {
//            recalibrate = true;
//        }
//        if (handIndex == 1 && Input.GetKeyDown(KeyCode.L))
//        {
//            recalibrate = true;
//        }
//    }

//    void LateUpdate()
//    {
//        if (sourceManager == null || modelRoot == null) return;
//        HandData data = (handIndex == 0) ? sourceManager.rightHandData : sourceManager.leftHandData;

//        // 如果失去追蹤，重置計時器
//        if (!data.is_tracked)
//        {
//            stabilityTimer = 0f;
//            return;
//        }

//        UpdateDriverSpheres(data);

//        // 如果請求重新校正 (或參數變更)
//        if (recalibrate)
//        {
//            // 嘗試立即校正
//            if (CheckSpheresAreValid())
//            {
//                CaptureConfiguration();
//                isInitialized = true;
//                Debug.Log($"HandBoneRetargeting: Hand {handIndex} Recalibrated.");
//            }
//            recalibrate = false;
//            return; // 當幀處理完畢
//        }

//        // 如果還沒初始化
//        if (!isInitialized)
//        {
//            if (manualCalibrationOnly)
//            {
//                // 手動模式：等待用戶按 R 或 L
//                return;
//            }

//            // 自動模式：等待穩定
//            if (CheckSpheresAreValid())
//            {
//                stabilityTimer += Time.deltaTime;
//                if (stabilityTimer >= autoCalibrationDelay)
//                {
//                    CaptureConfiguration();
//                    isInitialized = true;
//                    Debug.Log("HandBoneRetargeting: Auto Calibrated.");
//                }
//            }
//            return;
//        }

//        ApplyRetargeting();
//    }

//    // --- Debug Visualization ---
//    void OnGUI()
//    {
//        // 避免左右手 UI 重疊：右手在上方，左手在下方
//        float yPos = 10 + (handIndex * 220);

//        GUILayout.BeginArea(new Rect(10, yPos, 300, 200));
//        GUILayout.Box($"Hand Debug: {(handIndex == 0 ? "RIGHT HAND" : "LEFT HAND")}");

//        // 狀態顯示
//        GUILayout.BeginVertical("box");
//        GUILayout.Label($"Tracked: {(distinctSpheres[0].position != Vector3.zero)}");

//        // 校正狀態
//        if (isInitialized)
//            GUILayout.Label($"Calibrated: <color=lime>YES</color>");
//        else
//            GUILayout.Label($"Calibrated: <color=red>NO (Pending)</color>");

//        // 移動跟隨狀態
//        if (syncRootPosition)
//            GUILayout.Label($"Movement Sync: <color=lime>ON</color>");
//        else
//            GUILayout.Label($"Movement Sync: <color=white>OFF</color>");
//        GUILayout.EndVertical();

//        // 提示與操作
//        GUI.color = Color.yellow;
//        GUILayout.Label("Controls:");
//        if (handIndex == 0)
//            GUILayout.Label("[R] Key -> Calibrate Right Hand");
//        else
//            GUILayout.Label("[L] Key -> Calibrate Left Hand");

//        GUILayout.Label("[Space] -> Enable Movement");
//        GUI.color = Color.white;

//        GUILayout.Space(5);
//        if (GUILayout.Button("Force Recalibrate"))
//        {
//            recalibrate = true;
//        }
//        GUILayout.EndArea();
//    }

//    void OnDrawGizmos()
//    {
//        if (!Application.isPlaying || !isInitialized) return;

//        // 畫出 Palm Normal (紅色線)
//        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
//        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
//        Vector3 palmNormal;
//        if (handIndex == 0) palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
//        else palmNormal = Vector3.Cross(vPinky, vIndex).normalized;
//        if (invertAnimation) palmNormal = -palmNormal;

//        // Side Vector (藍色線)
//        Vector3 palmForward = (vIndex + vPinky).normalized;
//        Vector3 palmSide = Vector3.Cross(palmNormal, palmForward).normalized;

//        Gizmos.color = Color.red;
//        Gizmos.DrawRay(distinctSpheres[0].position, palmNormal * 0.1f);

//        Gizmos.color = Color.blue;
//        Gizmos.DrawRay(distinctSpheres[0].position, palmSide * 0.1f);

//        // 畫出每個 Driver Bone 的方向 (綠色線)
//        Gizmos.color = Color.green;
//        for (int i = 0; i < 21; i++)
//        {
//            if (distinctSpheres[i] != null)
//                Gizmos.DrawRay(distinctSpheres[i].position, distinctSpheres[i].forward * 0.02f);
//        }
//    }

//    // --- 核心邏輯 A: 捕捉初始 Offset ---
//    void CaptureConfiguration()
//    {
//        // 1. 計算 Driver 層的穩定座標系 (Stable Frame)
//        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
//        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
//        // [改進] 使用中指根部作為 Forward，比 Index+Pinky 平均值更穩定
//        Vector3 vMiddle = (distinctSpheres[9].position - distinctSpheres[0].position).normalized; // Wrist to MiddleMCP

//        Vector3 palmNormal;
//        if (handIndex == 0) // Right Hand
//            palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
//        else // Left Hand
//            palmNormal = Vector3.Cross(vPinky, vIndex).normalized;

//        if (invertAnimation) palmNormal = -palmNormal;
//        if (palmNormal.sqrMagnitude < 0.1f) palmNormal = Vector3.up;

//        // [混合邏輯] 計算兩種 Forward
//        // A. Planar Forward (Index + Pinky 的平均，舊邏輯，較平穩)
//        Vector3 planarForward = (vIndex + vPinky).normalized;
//        // B. Middle Forward (中指方向，新邏輯，較精確)
//        Vector3 middleForward = vMiddle;

//        // 根據權重混合
//        Vector3 palmForward = Vector3.Slerp(planarForward, middleForward, middleFingerInfluence);

//        // [關鍵修正] 優先保留 Forward (Result)，讓 Normal 去配合它
//        Vector3.OrthoNormalize(ref palmForward, ref palmNormal);

//        Vector3 palmSide = Vector3.Cross(palmNormal, palmForward).normalized;

//        // B. Wrist Offset & Position Recording
//        if (boneWrist)
//        {
//            Quaternion driverWristRot = Quaternion.LookRotation(palmForward, palmNormal);
//            boneRotationOffsets[0] = Quaternion.Inverse(driverWristRot) * boneWrist.rotation;

//            // 位移邏輯
//            initialDriverPos = distinctSpheres[0].position;

//            // [Anchor Logic] 記錄錨點初始位置
//            if (useMiddleFingerAsAnchor && distinctSpheres[9] != null)
//                initialDriverAnchorPos = distinctSpheres[9].position; // Middle MCP
//            else
//                initialDriverAnchorPos = distinctSpheres[0].position; // Wrist

//            Debug.Log($"[Calibration] AutoAlign: {autoAlignToWrist}, DriverPos: {initialDriverPos}");

//            // --- Auto Scale Logic (Uniform) ---
//            if (autoScaleModel && !preciseBoneFitting && modelRoot != null && middleMCP != null)
//            {
//                // 計算 Driver 手掌長度 (Wrist -> MiddleMCP)
//                float driverLen = Vector3.Distance(distinctSpheres[0].position, distinctSpheres[9].position);
//                // 計算 Model 手掌長度
//                float modelLen = Vector3.Distance(boneWrist.position, middleMCP.position);

//                if (modelLen > 0.001f)
//                {
//                    float scaleRatio = driverLen / modelLen;
//                    Vector3 originalScale = modelRoot.localScale;
//                    Vector3 newScale = new Vector3(
//                        Mathf.Sign(originalScale.x) * Mathf.Abs(originalScale.x * scaleRatio),
//                        Mathf.Sign(originalScale.y) * Mathf.Abs(originalScale.y * scaleRatio),
//                        Mathf.Sign(originalScale.z) * Mathf.Abs(originalScale.z * scaleRatio)
//                    );

//                    modelRoot.localScale = newScale;
//                    Debug.Log($"[Calibration] System Scaled Model by ratio: {scaleRatio:F2}");
//                }
//            }
//            // ------------------------

//            if (autoAlignToWrist)
//            {
//                // 自動對齊
//                initialModelPos = initialDriverPos;
//                boneWrist.position = initialModelPos;
//                Debug.Log($"[Calibration] Snapped Model to {initialModelPos}");
//            }
//            else
//            {
//                // 相對模式
//                initialModelPos = boneWrist.position;
//                Debug.Log($"[Calibration] Kept Model at {initialModelPos}");
//            }
//        }

//        // C. Finger Offsets & Scaling
//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++) // 處理 MCP, PIP, DIP (Tip 不需要旋轉/縮放)
//            {
//                Transform bone = fingerBonesList[f][b];
//                Transform childBone = fingerBonesList[f][b+1]; // 下一節骨頭，用來計算長度

//                if (bone == null) continue;

//                int startNode = fingerSphereIndices[f][b];
//                int endNode = fingerSphereIndices[f][b + 1];

//                Vector3 driverDir = (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;

//                // --- Precise Bone Fitting (每節骨頭縮放) ---
//                if (preciseBoneFitting && childBone != null)
//                {
//                    float driverDist = Vector3.Distance(distinctSpheres[startNode].position, distinctSpheres[endNode].position);
//                    float modelDist = Vector3.Distance(bone.position, childBone.position);

//                    if (modelDist > 0.0001f)
//                    {
//                        float ratio = driverDist / modelDist;
//                        // 簡單均勻縮放骨節
//                        bone.localScale *= ratio;
//                    }
//                }
//                // ----------------------------------

//                // Hybrid Reference
//                Quaternion driverRot;
//                if (f == 0) // Thumb
//                    driverRot = Quaternion.LookRotation(driverDir, palmNormal);
//                else // Other Fingers
//                    driverRot = Quaternion.LookRotation(driverDir, palmSide);

//                boneRotationOffsets[startNode] = Quaternion.Inverse(driverRot) * bone.rotation;
//            }
//        }
//    }

//    // --- 核心邏輯 B: 應用驅動 ---
//    void ApplyRetargeting()
//    {
//        // 1. 計算目前的 Frame
//        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
//        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
//        // [改進] 使用中指根部作為 Forward
//        Vector3 vMiddle = (distinctSpheres[9].position - distinctSpheres[0].position).normalized;

//        Vector3 palmNormal;
//        if (handIndex == 0) // Right Hand
//            palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
//        else // Left Hand
//            palmNormal = Vector3.Cross(vPinky, vIndex).normalized;

//        if (invertAnimation) palmNormal = -palmNormal;
//        if (palmNormal.sqrMagnitude < 0.1f) palmNormal = Vector3.up;

//        // [混合邏輯]
//        Vector3 planarForward = (vIndex + vPinky).normalized;
//        Vector3 middleForward = vMiddle;

//        Vector3 palmForward = Vector3.Slerp(planarForward, middleForward, middleFingerInfluence);

//        // [關鍵] 確保 Forward 優先，修正 Pitch 誤差
//        Vector3.OrthoNormalize(ref palmForward, ref palmNormal);

//        Vector3 palmSide = Vector3.Cross(palmNormal, palmForward).normalized;

//        Quaternion manualOffsetRot = Quaternion.Euler(globalRotationOffset);

//        // 2. Wrist
//        if (boneWrist)
//        {
//            if (syncRootPosition)
//            {
//                // [關鍵改進] 錨點位移邏輯
//                Vector3 currentDriverAnchor = (useMiddleFingerAsAnchor && distinctSpheres[9] != null) 
//                                              ? distinctSpheres[9].position 
//                                              : distinctSpheres[0].position;

//                // 計算「錨點」走了多少距離
//                Vector3 delta = currentDriverAnchor - initialDriverAnchorPos;

//                // 將這個位移量套用到 Model Wrist 上
//                // 原理：假設手整體是剛體移動，掌心的位移 = 手腕的位移
//                boneWrist.position = initialModelPos + delta + wristPivotOffset;
//            }

//            if (palmForward.sqrMagnitude > 0.01f)
//            {
//                Quaternion driverWristRot = Quaternion.LookRotation(palmForward, palmNormal);
//                boneWrist.rotation = driverWristRot * boneRotationOffsets[0] * manualOffsetRot;
//            }
//        }

//        // 3. Fingers
//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++)
//            {
//                Transform bone = fingerBonesList[f][b];
//                if (bone == null) continue;

//                int startNode = fingerSphereIndices[f][b];
//                int endNode = fingerSphereIndices[f][b + 1];

//                Vector3 driverDir = (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;

//                // A. Rotation Retargeting
//                if (driverDir.sqrMagnitude > 0.001f)
//                {
//                    // Hybrid Reference
//                    Quaternion driverRot;
//                    if (f == 0) // Thumb
//                        driverRot = Quaternion.LookRotation(driverDir, palmNormal);
//                    else // Other Fingers
//                        driverRot = Quaternion.LookRotation(driverDir, palmSide);

//                    bone.rotation = driverRot * boneRotationOffsets[startNode];
//                }

//                // B. Position Retargeting (Optional - Forces shape match)
//                if (syncFingerPositions && boneWrist != null)
//                {
//                    // Logic: BonePos = WristPos + (DriverBonePos - DriverWristPos)
//                    Vector3 relativePos = distinctSpheres[startNode].position - distinctSpheres[0].position;
//                    bone.position = boneWrist.position + relativePos;
//                }
//            }

//            // Tip Handling (Optional)
//            Transform tipBone = fingerBonesList[f][3];
//            if (syncFingerPositions && tipBone != null && boneWrist != null)
//            {
//                int tipNode = fingerSphereIndices[f][3];
//                Vector3 relativePos = distinctSpheres[tipNode].position - distinctSpheres[0].position;
//                tipBone.position = boneWrist.position + relativePos;
//            }
//        }
//    }

//    // --- 輔助函式 ---

//    // 檢查球體是否已經被 DLL 更新 (避免都在原點時就 Capture)
//    bool CheckSpheresAreValid()
//    {
//        // 檢查 Wrist 和 IndexMCP 是否重疊
//        float dist = Vector3.Distance(distinctSpheres[0].position, distinctSpheres[5].position);
//        return dist > 0.01f; // 只要有展開就當作有效
//    }

//    void UpdateDriverSpheres(HandData data)
//    {
//        for (int i = 0; i < 21; i++)
//        {
//            distinctSpheres[i].position = data.joint_positions[i].ToUnity();
//            if (showDriverSpheres) distinctSpheres[i].gameObject.SetActive(true);
//        }
//    }

//    void CreateDriverSpheres()
//    {
//        GameObject root = new GameObject($"HiddenDriver_Hand{handIndex}");
//        root.transform.SetParent(this.transform);
//        for (int i = 0; i < 21; i++)
//        {
//            GameObject sp = customSpherePrefab ? Instantiate(customSpherePrefab) : GameObject.CreatePrimitive(PrimitiveType.Sphere);
//            sp.transform.SetParent(root.transform);
//            sp.name = $"Driver_{i}";
//            sp.transform.localScale = Vector3.one * sphereSize;
//            if (!customSpherePrefab && sp.TryGetComponent<Collider>(out var c)) Destroy(c);
//            sp.SetActive(showDriverSpheres);
//            distinctSpheres[i] = sp.transform;
//        }
//    }

//    void SetupBoneHierarchy()
//    {
//        fingerBonesList = new Transform[][]
//        {
//            new Transform[] { thumbCMC, thumbMCP, thumbIP, thumbTip },
//            new Transform[] { indexMCP, indexPIP, indexDIP, indexTip },
//            new Transform[] { middleMCP, middlePIP, middleDIP, middleTip },
//            new Transform[] { ringMCP, ringPIP, ringDIP, ringTip },
//            new Transform[] { pinkyMCP, pinkyPIP, pinkyDIP, pinkyTip }
//        };

//        fingerSphereIndices = new int[][]
//        {
//            new int[] { 1, 2, 3, 4 },
//            new int[] { 5, 6, 7, 8 },
//            new int[] { 9, 10, 11, 12 },
//            new int[] { 13, 14, 15, 16 },
//            new int[] { 17, 18, 19, 20 }
//        };
//    }
//}



//using System.Collections.Generic;
//using UnityEngine;
//using HTON.Core;

///// <summary>
///// 通用型手部骨骼重定向 (Universal Hand Bone Retargeting) - Countdown Ver.
///// 特點：
///// 1. [NEW] Countdown Timer: 按下按鍵後倒數 3 秒才開始校正，讓用戶有時間擺姿勢。
///// 2. Stabilized: 60幀平均。
///// 3. Max Stability Defaults.
///// </summary>
//public class HandBoneRetargeting : MonoBehaviour
//{
//    public enum CalibrationType
//    {
//        FlatHand,   // 標準手刀 (最準確)
//        RelaxedHand // 放鬆姿勢 (手指微彎，程式會自動補償角度)
//    }

//    [Header("Data Source")]
//    public HTONManager sourceManager;
//    [Tooltip("0 = Right Hand, 1 = Left Hand")]
//    public int handIndex = 0;

//    [Header("Calibration Mode")]
//    [Tooltip("【校正姿勢設定】\nFlatHand: 必須伸直平放 (最準)\nRelaxedHand: 可以自然微彎與放鬆 (程式自動補償)")]
//    public CalibrationType calibrationPose = CalibrationType.FlatHand;

//    [Header("Retargeting Settings")]
//    [Tooltip("是否同步手腕的位移？")]
//    public bool syncRootPosition = true;

//    [Tooltip("是否同步所有手指關節的位移？")]
//    public bool syncFingerPositions = true;

//    [Tooltip("手指位置同步權重 (0.5 = 彈性混合)")]
//    [Range(0f, 1f)]
//    public float fingerPositionSyncWeight = 0.5f;

//    [Tooltip("是否防止骨骼拉伸 (建議開啟)")]
//    public bool preventBoneStretching = true;

//    [Tooltip("校正時是否自動將模型吸附到球體位置？")]
//    public bool autoAlignToWrist = false;
//    [Tooltip("校正時是否自動縮放模型尺寸以匹配手的大小？")]
//    public bool autoScaleModel = false;

//    [Tooltip("手動大小微調 (0.9 = 縮小, 1.1 = 放大, 解決穿模關鍵)")]
//    [Range(0.5f, 1.5f)]
//    public float handScaleCorrection = 1.0f;

//    [Tooltip("是否針對每一節手指進行長度調整")]
//    public bool preciseBoneFitting = false;
//    [Tooltip("動作反轉")]
//    public bool invertAnimation = false;

//    [Tooltip("手腕旋轉參考權重 (1.0 = 最穩定/鎖定中指骨)")]
//    [Range(0f, 1f)]
//    public float middleFingerInfluence = 1.0f;

//    [Tooltip("手動修正整體旋轉")]
//    public Vector3 globalRotationOffset = Vector3.zero;
//    [Tooltip("手動修正手腕位置偏移")]
//    public Vector3 wristPivotOffset = Vector3.zero;
//    [Tooltip("是否使用中指作為位移錨點")]
//    public bool useMiddleFingerAsAnchor = false;

//    [Tooltip("點擊此處可觸發重新校正")]
//    public bool recalibrate = false;

//    [Header("Calibration Settings")]
//    [Tooltip("【倒數計時】按下熱鍵後，等待幾秒才開始抓取？(讓您有時間把手伸出去)")]
//    public float startDelaySeconds = 3.0f; // [New Feature]

//    [Tooltip("穩定校正採樣幀數 (60幀 = 約1秒)")]
//    public int calibrationSampleFrames = 60;
//    [Tooltip("只允許手動校正")]
//    public bool manualCalibrationOnly = true;
//    public float autoCalibrationDelay = 0.5f;

//    // --- 內部結構 ---
//    private Transform[] distinctSpheres = new Transform[21];
//    private Transform[][] fingerBonesList;
//    private int[][] fingerSphereIndices;
//    private float[][] initialBoneLengths;
//    private Quaternion[] boneRotationOffsets = new Quaternion[21];

//    private Vector3 initialModelPos;
//    private Vector3 initialDriverPos;
//    private Vector3 initialDriverAnchorPos;
//    private Vector3 initialModelScale;

//    private bool isInitialized = false;

//    // --- 穩定校正變數 ---
//    private bool isCountingDown = false; // [New]
//    private float currentDelayTimer = 0f; // [New]
//    private bool isCalibrating = false;
//    private int sampleCounter = 0;

//    private Vector3 sumWristPos = Vector3.zero;
//    private Vector3 sumMiddleMCPPos = Vector3.zero;
//    private Vector3 sumPalmForward = Vector3.zero;
//    private Vector3 sumPalmNormal = Vector3.zero;
//    private Vector3[] sumFingerDirs = new Vector3[15];

//    [Header("Model Bone References")]
//    public Transform modelRoot;
//    public Transform boneWrist;
//    [Header("Thumb (1-4)")]
//    public Transform thumbCMC; public Transform thumbMCP; public Transform thumbIP; public Transform thumbTip;
//    [Header("Index (5-8)")]
//    public Transform indexMCP; public Transform indexPIP; public Transform indexDIP; public Transform indexTip;
//    [Header("Middle (9-12)")]
//    public Transform middleMCP; public Transform middlePIP; public Transform middleDIP; public Transform middleTip;
//    [Header("Ring (13-16)")]
//    public Transform ringMCP; public Transform ringPIP; public Transform ringDIP; public Transform ringTip;
//    [Header("Pinky (17-20)")]
//    public Transform pinkyMCP; public Transform pinkyPIP; public Transform pinkyDIP; public Transform pinkyTip;

//    [Header("Debug")]
//    public bool showDriverSpheres = false;
//    public float sphereSize = 0.015f;
//    public GameObject customSpherePrefab;

//    void Start()
//    {
//        CreateDriverSpheres();
//        SetupBoneHierarchy();
//    }

//    void Update()
//    {
//        // 熱鍵觸發 -> 先進入倒數
//        if (Input.GetKeyDown(KeyCode.Space))
//        {
//            syncRootPosition = true;
//            PreStartCalibration();
//        }
//        if ((handIndex == 0 && Input.GetKeyDown(KeyCode.R)) ||
//            (handIndex == 1 && Input.GetKeyDown(KeyCode.L)))
//        {
//            PreStartCalibration();
//        }

//        // Inspector 觸發 -> 立即校正 (不用倒數)
//        if (recalibrate)
//        {
//            recalibrate = false;
//            StartCalibrationImmediate();
//        }

//        // 倒數計時邏輯
//        if (isCountingDown)
//        {
//            currentDelayTimer -= Time.deltaTime;
//            if (currentDelayTimer <= 0)
//            {
//                isCountingDown = false;
//                StartCalibrationImmediate();
//            }
//        }
//    }

//    void LateUpdate()
//    {
//        if (sourceManager == null || modelRoot == null) return;
//        HandData data = (handIndex == 0) ? sourceManager.rightHandData : sourceManager.leftHandData;

//        if (!data.is_tracked) return;

//        UpdateDriverSpheres(data);

//        // 1. Calibration Logic
//        if (isCalibrating)
//        {
//            ProcessCalibrationStep();
//            return;
//        }

//        // 2. Auto Start Logic (No countdown for auto mode)
//        if (!isInitialized && !manualCalibrationOnly)
//        {
//            if (CheckSpheresAreValid())
//            {
//                StartCalibrationImmediate();
//            }
//        }

//        // 3. Retargeting Logic
//        if (isInitialized)
//        {
//            ApplyRetargeting();
//        }
//    }

//    // --- Calibration Flow ---

//    void PreStartCalibration()
//    {
//        // 開始倒數
//        currentDelayTimer = startDelaySeconds;
//        isCountingDown = true;
//        isCalibrating = false; // 確保不會衝突
//        Debug.Log($"[Calibration] Countdown Started: {startDelaySeconds}s");
//    }

//    void StartCalibrationImmediate()
//    {
//        if (!CheckSpheresAreValid())
//        {
//            isCountingDown = false; // Cancel
//            return;
//        }

//        isCalibrating = true;
//        sampleCounter = 0;

//        sumWristPos = Vector3.zero;
//        sumMiddleMCPPos = Vector3.zero;
//        sumPalmForward = Vector3.zero;
//        sumPalmNormal = Vector3.zero;
//        for (int i = 0; i < 15; i++) sumFingerDirs[i] = Vector3.zero;

//        Debug.Log($"[Calibration] Capturing... Hold still for {calibrationSampleFrames} frames.");
//    }

//    void ProcessCalibrationStep()
//    {
//        if (!CheckSpheresAreValid())
//        {
//            isCalibrating = false;
//            return;
//        }

//        // A. Accumulate Geometry
//        sumWristPos += distinctSpheres[0].position;
//        if (distinctSpheres[9] != null) sumMiddleMCPPos += distinctSpheres[9].position;

//        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
//        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
//        Vector3 vMiddle = (distinctSpheres[9].position - distinctSpheres[0].position).normalized;

//        Vector3 palmNormal;
//        if (handIndex == 0) palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
//        else palmNormal = Vector3.Cross(vPinky, vIndex).normalized;
//        if (invertAnimation) palmNormal = -palmNormal;
//        if (palmNormal.sqrMagnitude < 0.1f) palmNormal = Vector3.up;

//        Vector3 planarForward = (vIndex + vPinky).normalized;
//        Vector3 middleForward = vMiddle;
//        // Blend weighted forward
//        Vector3 palmForward = Vector3.Slerp(planarForward, middleForward, middleFingerInfluence);

//        // Stabilize Rotation
//        Vector3.OrthoNormalize(ref palmForward, ref palmNormal);

//        sumPalmForward += palmForward;
//        sumPalmNormal += palmNormal;

//        // B. Accumulate Finger Directions
//        int dirIndex = 0;
//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++)
//            {
//                int startNode = fingerSphereIndices[f][b];
//                int endNode = fingerSphereIndices[f][b + 1];
//                Vector3 dir = (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;
//                sumFingerDirs[dirIndex] = dir;
//                dirIndex++;
//            }
//        }

//        // C. Check Progress
//        sampleCounter++;
//        if (sampleCounter >= calibrationSampleFrames) FinishCalibration();
//    }

//    void FinishCalibration()
//    {
//        float n = (float)sampleCounter;
//        Vector3 avgWristPos = sumWristPos / n;
//        Vector3 avgMiddleMCPPos = sumMiddleMCPPos / n;

//        // Average Rotation vectors
//        Vector3 avgPalmForward = sumPalmForward.normalized;
//        Vector3 avgPalmNormal = sumPalmNormal.normalized;
//        Vector3.OrthoNormalize(ref avgPalmForward, ref avgPalmNormal);
//        Vector3 avgPalmSide = Vector3.Cross(avgPalmNormal, avgPalmForward).normalized;

//        // 1. Wrist Calibration
//        if (boneWrist)
//        {
//            Quaternion driverWristRot = Quaternion.LookRotation(avgPalmForward, avgPalmNormal);
//            boneRotationOffsets[0] = Quaternion.Inverse(driverWristRot) * boneWrist.rotation;
//            initialDriverPos = avgWristPos;

//            if (useMiddleFingerAsAnchor) initialDriverAnchorPos = avgMiddleMCPPos;
//            else initialDriverAnchorPos = avgWristPos;

//            if (autoScaleModel && !preciseBoneFitting && modelRoot != null && middleMCP != null)
//            {
//                float driverLen = Vector3.Distance(avgWristPos, avgMiddleMCPPos);
//                float modelLen = Vector3.Distance(boneWrist.position, middleMCP.position);
//                if (modelLen > 0.001f)
//                {
//                    float scaleRatio = driverLen / modelLen;
//                    Vector3 s = modelRoot.localScale;
//                    modelRoot.localScale = new Vector3(Mathf.Sign(s.x) * Mathf.Abs(s.x * scaleRatio), Mathf.Sign(s.y) * Mathf.Abs(s.y * scaleRatio), Mathf.Sign(s.z) * Mathf.Abs(s.z * scaleRatio));
//                }
//            }
//            if (modelRoot != null) initialModelScale = modelRoot.localScale;

//            if (autoAlignToWrist)
//            {
//                initialModelPos = initialDriverPos;
//                boneWrist.position = initialModelPos;
//            }
//            else initialModelPos = boneWrist.position;
//        }

//        // 2. Finger Calibration
//        int dirIndex = 0;
//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++)
//            {
//                Transform bone = fingerBonesList[f][b];
//                Transform childBone = fingerBonesList[f][b + 1];

//                if (bone != null)
//                {
//                    Vector3 avgDir = sumFingerDirs[dirIndex].normalized;
//                    if (childBone != null) initialBoneLengths[f][b] = Vector3.Distance(bone.position, childBone.position);

//                    // --- [Logic] Relaxed Calibration Compensation ---
//                    Quaternion driverRot;
//                    if (f == 0) // Thumb
//                    {
//                        driverRot = Quaternion.LookRotation(avgDir, avgPalmNormal);
//                    }
//                    else // Fingers
//                    {
//                        if (calibrationPose == CalibrationType.RelaxedHand)
//                        {
//                            Vector3 straightenedDir = Quaternion.AngleAxis(-15f, avgPalmSide) * avgDir;
//                            driverRot = Quaternion.LookRotation(straightenedDir, avgPalmSide);
//                        }
//                        else
//                        {
//                            driverRot = Quaternion.LookRotation(avgDir, avgPalmSide);
//                        }
//                    }

//                    boneRotationOffsets[fingerSphereIndices[f][b]] = Quaternion.Inverse(driverRot) * bone.rotation;
//                }
//                dirIndex++;
//            }
//        }

//        isCalibrating = false;
//        isInitialized = true;
//        Debug.Log("[Calibration] Finished.");
//    }

//    // --- Retargeting Core ---
//    void ApplyRetargeting()
//    {
//        // A. Scale Correction
//        if (modelRoot != null && initialModelScale.sqrMagnitude > 0.001f)
//            modelRoot.localScale = initialModelScale * handScaleCorrection;

//        // B. Calculate Frame (Instant)
//        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
//        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
//        Vector3 vMiddle = (distinctSpheres[9].position - distinctSpheres[0].position).normalized;

//        Vector3 palmNormal;
//        if (handIndex == 0) palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
//        else palmNormal = Vector3.Cross(vPinky, vIndex).normalized;

//        if (invertAnimation) palmNormal = -palmNormal;
//        if (palmNormal.sqrMagnitude < 0.1f) palmNormal = Vector3.up;

//        Vector3 planarForward = (vIndex + vPinky).normalized;
//        Vector3 middleForward = vMiddle;
//        Vector3 palmForward = Vector3.Slerp(planarForward, middleForward, middleFingerInfluence);
//        Vector3.OrthoNormalize(ref palmForward, ref palmNormal);
//        Vector3 palmSide = Vector3.Cross(palmNormal, palmForward).normalized;

//        Quaternion manualOffsetRot = Quaternion.Euler(globalRotationOffset);

//        // C. Wrist Retargeting
//        if (boneWrist)
//        {
//            if (syncRootPosition)
//            {
//                Vector3 currentDriverAnchor = (useMiddleFingerAsAnchor && distinctSpheres[9] != null) ? distinctSpheres[9].position : distinctSpheres[0].position;
//                Vector3 delta = currentDriverAnchor - initialDriverAnchorPos;
//                boneWrist.position = initialModelPos + delta + wristPivotOffset;
//            }
//            if (palmForward.sqrMagnitude > 0.01f)
//            {
//                Quaternion driverWristRot = Quaternion.LookRotation(palmForward, palmNormal);
//                boneWrist.rotation = driverWristRot * boneRotationOffsets[0] * manualOffsetRot;
//            }
//        }

//        // D. Finger Retargeting
//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++)
//            {
//                Transform bone = fingerBonesList[f][b];
//                if (bone == null) continue;

//                int startNode = fingerSphereIndices[f][b];
//                int endNode = fingerSphereIndices[f][b + 1];
//                Vector3 driverDir = (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;

//                if (driverDir.sqrMagnitude > 0.001f)
//                {
//                    Quaternion driverRot;
//                    if (f == 0) driverRot = Quaternion.LookRotation(driverDir, palmNormal);
//                    else driverRot = Quaternion.LookRotation(driverDir, palmSide);
//                    bone.rotation = driverRot * boneRotationOffsets[startNode];
//                }

//                if ((b > 0 || (b == 0 && syncFingerPositions)) && fingerPositionSyncWeight > 0.001f && boneWrist != null)
//                {
//                    Vector3 relativePos = distinctSpheres[startNode].position - distinctSpheres[0].position;
//                    Vector3 targetPos = boneWrist.position + relativePos;
//                    Vector3 finalPos = Vector3.Lerp(bone.position, targetPos, fingerPositionSyncWeight);
//                    if (preventBoneStretching && b > 0)
//                    {
//                        Transform parent = fingerBonesList[f][b - 1];
//                        if (parent) finalPos = parent.position + (finalPos - parent.position).normalized * initialBoneLengths[f][b - 1];
//                    }
//                    bone.position = finalPos;
//                }
//            }
//            Transform tip = fingerBonesList[f][3];
//            if (tip && fingerPositionSyncWeight > 0.001f && boneWrist != null)
//            {
//                int tipNode = fingerSphereIndices[f][3];
//                Vector3 relativePos = distinctSpheres[tipNode].position - distinctSpheres[0].position;
//                Vector3 target = boneWrist.position + relativePos;
//                Vector3 final = Vector3.Lerp(tip.position, target, fingerPositionSyncWeight);
//                if (preventBoneStretching) final = fingerBonesList[f][2].position + (final - fingerBonesList[f][2].position).normalized * initialBoneLengths[f][2];
//                tip.position = final;
//            }
//        }
//    }

//    bool CheckSpheresAreValid()
//    {
//        if (distinctSpheres[0] == null || distinctSpheres[5] == null) return false;
//        return Vector3.Distance(distinctSpheres[0].position, distinctSpheres[5].position) > 0.01f;
//    }

//    void UpdateDriverSpheres(HandData data)
//    {
//        for (int i = 0; i < 21; i++)
//        {
//            distinctSpheres[i].position = data.joint_positions[i].ToUnity();
//            if (showDriverSpheres) distinctSpheres[i].gameObject.SetActive(true);
//        }
//    }

//    void CreateDriverSpheres()
//    {
//        GameObject root = new GameObject($"HiddenDriver_Hand{handIndex}");
//        root.transform.SetParent(this.transform);
//        for (int i = 0; i < 21; i++)
//        {
//            GameObject sp = customSpherePrefab ? Instantiate(customSpherePrefab) : GameObject.CreatePrimitive(PrimitiveType.Sphere);
//            sp.transform.SetParent(root.transform);
//            sp.name = $"Driver_{i}";
//            sp.transform.localScale = Vector3.one * sphereSize;
//            if (!customSpherePrefab && sp.TryGetComponent<Collider>(out var c)) Destroy(c);
//            sp.SetActive(showDriverSpheres);
//            distinctSpheres[i] = sp.transform;
//        }
//    }

//    void SetupBoneHierarchy()
//    {
//        fingerBonesList = new Transform[][]
//        {
//            new Transform[] { thumbCMC, thumbMCP, thumbIP, thumbTip },
//            new Transform[] { indexMCP, indexPIP, indexDIP, indexTip },
//            new Transform[] { middleMCP, middlePIP, middleDIP, middleTip },
//            new Transform[] { ringMCP, ringPIP, ringDIP, ringTip },
//            new Transform[] { pinkyMCP, pinkyPIP, pinkyDIP, pinkyTip }
//        };

//        initialBoneLengths = new float[5][];
//        for (int i = 0; i < 5; i++) initialBoneLengths[i] = new float[4];

//        fingerSphereIndices = new int[][]
//        {
//            new int[] { 1, 2, 3, 4 },
//            new int[] { 5, 6, 7, 8 },
//            new int[] { 9, 10, 11, 12 },
//            new int[] { 13, 14, 15, 16 },
//            new int[] { 17, 18, 19, 20 }
//        };
//    }

//    // --- GUI ---
//    void OnGUI()
//    {
//        float yPos = 10 + (handIndex * 220);
//        GUILayout.BeginArea(new Rect(10, yPos, 400, 250));
//        GUILayout.Box($"Hand Debug: {(handIndex == 0 ? "RIGHT" : "LEFT")}");

//        GUILayout.BeginVertical("box");

//        if (isCountingDown)
//        {
//            GUI.color = Color.cyan;
//            GUILayout.Label($"GET READY: <size=30>{Mathf.CeilToInt(currentDelayTimer)}</size>");
//            GUILayout.Label("Position your hands now!");
//            GUI.color = Color.white;
//        }
//        else if (isCalibrating)
//        {
//            GUI.color = Color.yellow;
//            GUILayout.Label($"CALIBRATING... Keep Still!");
//            float progress = (float)sampleCounter / calibrationSampleFrames;
//            GUILayout.HorizontalSlider(progress, 0f, 1f);
//            GUILayout.Label($"{sampleCounter}/{calibrationSampleFrames} Frames");
//            GUI.color = Color.white;
//        }
//        else
//        {
//            GUILayout.Label($"Calibrated: {(isInitialized ? "<color=lime>YES</color>" : "<color=red>NO</color>")}");
//        }

//        GUILayout.Label($"Root Sync: {(syncRootPosition ? "ON" : "OFF")}");
//        GUILayout.EndVertical();

//        GUI.color = Color.cyan;
//        GUILayout.Label($"Pose: {calibrationPose}");
//        GUI.color = Color.yellow;
//        GUILayout.Label("Controls: Press [Space] -> 3s Delay");
//        GUI.color = Color.white;

//        if (GUILayout.Button("Start 3s Countdown")) PreStartCalibration();
//        if (GUILayout.Button("Trigger Immediate (Debug)")) StartCalibrationImmediate();
//        GUILayout.EndArea();
//    }

//    void OnDrawGizmos()
//    {
//        if (!Application.isPlaying || !isInitialized) return;
//        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
//        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
//        Vector3 palmNormal;
//        if (handIndex == 0) palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
//        else palmNormal = Vector3.Cross(vPinky, vIndex).normalized;
//        if (invertAnimation) palmNormal = -palmNormal;
//        Vector3 palmForward = (vIndex + vPinky).normalized;
//        Gizmos.color = Color.red; Gizmos.DrawRay(distinctSpheres[0].position, palmNormal * 0.1f);
//    }
//}



//using System.Collections.Generic;
//using UnityEngine;
//using HTON.Core;

///// <summary>
///// 通用型手部骨骼重定向 (Universal Hand Bone Retargeting) - User Preferred Ver.
///// 特點：
///// 1. Auto Align 預設開啟，解決無法吸附手腕的問題。
///// 2. Live Snap: 倒數時模型就會吸附，方便對位。
///// 3. Swap Hand: 預留左右手互換開關。
///// </summary>
//public class HandBoneRetargeting : MonoBehaviour
//{
//    public enum CalibrationType
//    {
//        FlatHand,   // 標準手刀
//        RelaxedHand // 放鬆姿勢
//    }

//    [Header("Data Source")]
//    public HTONManager sourceManager;
//    [Tooltip("0 = Right Hand, 1 = Left Hand")]
//    public int handIndex = 0;
//    [Tooltip("解決左右手數據顛倒問題")]
//    public bool swapHandData = false; // [Added Feature]

//    [Header("Calibration Mode")]
//    public CalibrationType calibrationPose = CalibrationType.FlatHand;

//    [Header("Retargeting Settings")]
//    public bool syncRootPosition = true;
//    public bool syncFingerPositions = true;
//    [Range(0f, 1f)]
//    public float fingerPositionSyncWeight = 0.5f;
//    public bool preventBoneStretching = true;

//    [Tooltip("【重要】開啟此項，校正後手會自動吸附到黃球位置")]
//    public bool autoAlignToWrist = true; // [Changed Default to TRUE]

//    public bool autoScaleModel = false;
//    [Range(0.5f, 1.5f)]
//    public float handScaleCorrection = 1.0f;
//    public bool preciseBoneFitting = false;
//    public bool invertAnimation = false;
//    [Range(0f, 1f)]
//    public float middleFingerInfluence = 1.0f;

//    public Vector3 globalRotationOffset = Vector3.zero;
//    public Vector3 wristPivotOffset = Vector3.zero;
//    public bool useMiddleFingerAsAnchor = false;
//    public bool recalibrate = false;

//    [Header("Calibration Settings")]
//    public float startDelaySeconds = 3.0f;
//    public int calibrationSampleFrames = 60;
//    public bool manualCalibrationOnly = true;

//    // --- Internal ---
//    private Transform[] distinctSpheres = new Transform[21];
//    private Transform[][] fingerBonesList;
//    private int[][] fingerSphereIndices;
//    private float[][] initialBoneLengths;
//    private Quaternion[] boneRotationOffsets = new Quaternion[21];

//    private Vector3 initialModelPos;
//    private Vector3 initialDriverPos;
//    private Vector3 initialDriverAnchorPos;
//    private Vector3 initialModelScale;

//    private bool isInitialized = false;
//    private bool isCountingDown = false;
//    private float currentDelayTimer = 0f;
//    private bool isCalibrating = false;
//    private int sampleCounter = 0;

//    private Vector3 sumWristPos = Vector3.zero;
//    private Vector3 sumMiddleMCPPos = Vector3.zero;
//    private Vector3 sumPalmForward = Vector3.zero;
//    private Vector3 sumPalmNormal = Vector3.zero;
//    private Vector3[] sumFingerDirs = new Vector3[15];

//    [Header("Model Bone References")]
//    public Transform modelRoot;
//    public Transform boneWrist;
//    [Header("Fingers")]
//    public Transform thumbCMC; public Transform thumbMCP; public Transform thumbIP; public Transform thumbTip;
//    public Transform indexMCP; public Transform indexPIP; public Transform indexDIP; public Transform indexTip;
//    public Transform middleMCP; public Transform middlePIP; public Transform middleDIP; public Transform middleTip;
//    public Transform ringMCP; public Transform ringPIP; public Transform ringDIP; public Transform ringTip;
//    public Transform pinkyMCP; public Transform pinkyPIP; public Transform pinkyDIP; public Transform pinkyTip;

//    [Header("Debug")]
//    public GameObject customSpherePrefab;

//    void Start()
//    {
//        CreateDriverSpheres();
//        SetupBoneHierarchy();
//        if (modelRoot) initialModelScale = modelRoot.localScale;
//    }

//    void Update()
//    {
//        if (Input.GetKeyDown(KeyCode.Space) ||
//            (handIndex == 0 && Input.GetKeyDown(KeyCode.R)) ||
//            (handIndex == 1 && Input.GetKeyDown(KeyCode.L)))
//        {
//            PreStartCalibration();
//        }

//        if (recalibrate)
//        {
//            recalibrate = false;
//            StartCalibrationImmediate();
//        }

//        if (isCountingDown)
//        {
//            currentDelayTimer -= Time.deltaTime;
//            if (currentDelayTimer <= 0)
//            {
//                isCountingDown = false;
//                StartCalibrationImmediate();
//            }
//        }
//    }

//    void LateUpdate()
//    {
//        if (sourceManager == null || modelRoot == null) return;

//        // Swap Logic
//        int targetIndex = handIndex;
//        if (swapHandData) targetIndex = (handIndex == 0) ? 1 : 0;

//        HandData data = (targetIndex == 0) ? sourceManager.rightHandData : sourceManager.leftHandData;

//        if (!data.is_tracked) return;

//        UpdateDriverSpheres(data);

//        if (isCountingDown && boneWrist != null && autoAlignToWrist)
//        {
//            // 1. Position Snap
//            boneWrist.position = distinctSpheres[0].position + wristPivotOffset;

//            // 2. [New Feature] Vector Alignment Preview
//            // 讓手指在倒數時就視覺上對齊球體方向
//            AlignFingersToSpheres_Preview();
//        }

//        if (isCalibrating)
//        {
//            ProcessCalibrationStep();
//            return;
//        }

//        if (!isInitialized && !manualCalibrationOnly)
//        {
//            if (CheckSpheresAreValid()) StartCalibrationImmediate();
//        }

//        if (isInitialized)
//        {
//            ApplyRetargeting();
//        }
//    }

//    // [New Feature] 讓手指在校正/倒數時 "視覺對齊" 球體向量 (不改變數據，僅預覽)
//    void AlignFingersToSpheres_Preview()
//    {
//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++)
//            {
//                Transform bone = fingerBonesList[f][b];
//                Transform child = fingerBonesList[f][b + 1];
//                if (bone == null || child == null) continue;

//                int startNode = fingerSphereIndices[f][b];
//                int endNode = fingerSphereIndices[f][b + 1];
//                if (distinctSpheres[startNode] == null || distinctSpheres[endNode] == null) continue;

//                Vector3 boneDir = (child.position - bone.position).normalized;
//                Vector3 driverDir = (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;

//                // 計算將骨骼向量旋轉到球體向量所需的旋轉
//                Quaternion alignRot = Quaternion.FromToRotation(boneDir, driverDir);
//                bone.rotation = alignRot * bone.rotation;
//            }
//        }
//    }

//    void PreStartCalibration()
//    {
//        currentDelayTimer = startDelaySeconds;
//        isCountingDown = true;
//        isCalibrating = false;

//        Debug.Log($"[Calibration] Countdown Started: {startDelaySeconds}s");
//    }

//    void StartCalibrationImmediate()
//    {
//        if (!CheckSpheresAreValid())
//        {
//            isCountingDown = false;
//            return;
//        }

//        // [User Request] Snap First
//        if (autoAlignToWrist && modelRoot != null && boneWrist != null)
//        {
//            Vector3 targetPos = distinctSpheres[0].position + wristPivotOffset;
//            Vector3 currentPos = boneWrist.position;
//            Vector3 delta = targetPos - currentPos;
//            modelRoot.position += delta;
//            initialModelPos = boneWrist.position;

//            // [New] Apply the preview alignment permanently for the capture frame
//            AlignFingersToSpheres_Preview();
//        }

//        isCalibrating = true;
//        sampleCounter = 0;
//        sumWristPos = Vector3.zero;
//        sumMiddleMCPPos = Vector3.zero;
//        sumPalmForward = Vector3.zero;
//        sumPalmNormal = Vector3.zero;
//        for (int i = 0; i < 15; i++) sumFingerDirs[i] = Vector3.zero;

//        Debug.Log("Capturing...");
//    }

//    void ProcessCalibrationStep()
//    {
//        if (!CheckSpheresAreValid()) return;

//        sumWristPos += distinctSpheres[0].position;
//        if (distinctSpheres[9] != null) sumMiddleMCPPos += distinctSpheres[9].position;

//        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
//        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
//        Vector3 vMiddle = (distinctSpheres[9].position - distinctSpheres[0].position).normalized;

//        Vector3 palmNormal;
//        if (handIndex == 0) palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
//        else palmNormal = Vector3.Cross(vPinky, vIndex).normalized;

//        if (invertAnimation) palmNormal = -palmNormal;
//        if (palmNormal.sqrMagnitude < 0.1f) palmNormal = Vector3.up;

//        Vector3 palmForward = Vector3.Slerp((vIndex + vPinky).normalized, vMiddle, middleFingerInfluence);
//        Vector3.OrthoNormalize(ref palmForward, ref palmNormal);

//        sumPalmForward += palmForward;
//        sumPalmNormal += palmNormal;

//        // Finger Dirs
//        int dirIndex = 0;
//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++)
//            {
//                int startNode = fingerSphereIndices[f][b];
//                int endNode = fingerSphereIndices[f][b + 1];
//                sumFingerDirs[dirIndex] += (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;
//                dirIndex++;
//            }
//        }

//        sampleCounter++;
//        if (sampleCounter >= calibrationSampleFrames) FinishCalibration();
//    }

//    void FinishCalibration()
//    {
//        float n = (float)sampleCounter;
//        Vector3 avgWristPos = sumWristPos / n;
//        Vector3 avgMiddleMCPPos = sumMiddleMCPPos / n;
//        Vector3 avgPalmForward = sumPalmForward.normalized;
//        Vector3 avgPalmNormal = sumPalmNormal.normalized;
//        Vector3.OrthoNormalize(ref avgPalmForward, ref avgPalmNormal);
//        Vector3 avgPalmSide = Vector3.Cross(avgPalmNormal, avgPalmForward).normalized;

//        // 1. Scale Logic
//        if (autoScaleModel && !preciseBoneFitting && modelRoot != null && middleMCP != null)
//        {
//            float driverLen = Vector3.Distance(avgWristPos, avgMiddleMCPPos);
//            if (initialModelScale.sqrMagnitude < 0.001f) initialModelScale = modelRoot.localScale;
//            modelRoot.localScale = initialModelScale;

//            float modelLen = Vector3.Distance(boneWrist.position, middleMCP.position);

//            if (modelLen > 0.001f)
//            {
//                float scaleRatio = driverLen / modelLen;
//                Vector3 s = modelRoot.localScale;
//                Vector3 newScale = new Vector3(
//                    Mathf.Sign(s.x) * Mathf.Abs(s.x * scaleRatio),
//                    Mathf.Sign(s.y) * Mathf.Abs(s.y * scaleRatio),
//                    Mathf.Sign(s.z) * Mathf.Abs(s.z * scaleRatio)
//                );
//                modelRoot.localScale = newScale;
//                initialModelScale = newScale;
//                Debug.Log($"[Auto Scale] Applied Ratio: {scaleRatio}");
//            }
//        }

//        // 2. Wrist Calibration
//        if (boneWrist)
//        {
//            Quaternion driverWristRot = Quaternion.LookRotation(avgPalmForward, avgPalmNormal);
//            boneRotationOffsets[0] = Quaternion.Inverse(driverWristRot) * boneWrist.rotation;

//            initialDriverPos = avgWristPos;
//            initialDriverAnchorPos = useMiddleFingerAsAnchor ? avgMiddleMCPPos : avgWristPos;

//            if (autoAlignToWrist)
//            {
//                initialModelPos = initialDriverPos;
//                boneWrist.position = initialModelPos;
//            }
//            else
//            {
//                initialModelPos = boneWrist.position;
//            }
//        }

//        // 3. Finger Calibration [Refined Vector Alignment]
//        int dirIndex = 0;
//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++)
//            {
//                Transform bone = fingerBonesList[f][b];
//                Transform childBone = fingerBonesList[f][b + 1];

//                if (bone != null)
//                {
//                    Vector3 avgDir = sumFingerDirs[dirIndex].normalized;
//                    if (childBone != null) initialBoneLengths[f][b] = Vector3.Distance(bone.position, childBone.position);

//                    // Use standard LookRotation logic to capture the rotational frame difference
//                    // This relies on the "Snap Preview" having aligned them roughly, or just standard diff
//                    Quaternion driverRot;
//                    if (f == 0) driverRot = Quaternion.LookRotation(avgDir, avgPalmNormal);
//                    else driverRot = Quaternion.LookRotation(avgDir, avgPalmSide);

//                    boneRotationOffsets[fingerSphereIndices[f][b]] = Quaternion.Inverse(driverRot) * bone.rotation;
//                }
//                dirIndex++;
//            }
//        }

//        isCalibrating = false;
//        isInitialized = true;
//        Debug.Log("[Calibration] Finished.");
//    }

//    void ApplyRetargeting()
//    {
//        // A. Scale (Persistent)
//        if (autoScaleModel && initialModelScale.sqrMagnitude > 0.001f)
//            modelRoot.localScale = initialModelScale * handScaleCorrection;

//        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
//        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
//        Vector3 vMiddle = (distinctSpheres[9].position - distinctSpheres[0].position).normalized;

//        Vector3 palmNormal;
//        if (handIndex == 0) palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
//        else palmNormal = Vector3.Cross(vPinky, vIndex).normalized;

//        if (invertAnimation) palmNormal = -palmNormal;
//        if (palmNormal.sqrMagnitude < 0.1f) palmNormal = Vector3.up;

//        Vector3 palmForward = Vector3.Slerp((vIndex + vPinky).normalized, vMiddle, middleFingerInfluence);
//        Vector3.OrthoNormalize(ref palmForward, ref palmNormal);
//        Vector3 palmSide = Vector3.Cross(palmNormal, palmForward).normalized;

//        Quaternion manualOffsetRot = Quaternion.Euler(globalRotationOffset);

//        if (boneWrist)
//        {
//            if (syncRootPosition)
//            {
//                Vector3 currentDriverAnchor = (useMiddleFingerAsAnchor && distinctSpheres[9] != null) ? distinctSpheres[9].position : distinctSpheres[0].position;
//                Vector3 delta = currentDriverAnchor - initialDriverAnchorPos;
//                boneWrist.position = initialModelPos + delta + wristPivotOffset;
//            }

//            if (palmForward.sqrMagnitude > 0.01f)
//            {
//                Quaternion driverWristRot = Quaternion.LookRotation(palmForward, palmNormal);
//                boneWrist.rotation = driverWristRot * boneRotationOffsets[0] * manualOffsetRot;
//            }
//        }

//        for (int f = 0; f < 5; f++)
//        {
//            for (int b = 0; b < 3; b++)
//            {
//                Transform bone = fingerBonesList[f][b];
//                if (bone == null) continue;

//                int startNode = fingerSphereIndices[f][b];
//                int endNode = fingerSphereIndices[f][b + 1];
//                Vector3 driverDir = (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;

//                if (driverDir.sqrMagnitude > 0.001f)
//                {
//                    Quaternion driverRot;
//                    if (f == 0) driverRot = Quaternion.LookRotation(driverDir, palmNormal);
//                    else driverRot = Quaternion.LookRotation(driverDir, palmSide);
//                    bone.rotation = driverRot * boneRotationOffsets[startNode];
//                }

//                if ((b > 0 || (b == 0 && syncFingerPositions)) && fingerPositionSyncWeight > 0.001f && boneWrist != null)
//                {
//                    Vector3 relativePos = distinctSpheres[startNode].position - distinctSpheres[0].position;
//                    Vector3 targetPos = boneWrist.position + relativePos;
//                    Vector3 finalPos = Vector3.Lerp(bone.position, targetPos, fingerPositionSyncWeight);
//                    if (preventBoneStretching && b > 0)
//                    {
//                        Transform parent = fingerBonesList[f][b - 1];
//                        if (parent) finalPos = parent.position + (finalPos - parent.position).normalized * initialBoneLengths[f][b - 1];
//                    }
//                    bone.position = finalPos;
//                }
//            }
//            Transform tip = fingerBonesList[f][3];
//            if (tip && syncFingerPositions && fingerPositionSyncWeight > 0.001f && boneWrist != null)
//            {
//                int tipNode = fingerSphereIndices[f][3];
//                Vector3 relativePos = distinctSpheres[tipNode].position - distinctSpheres[0].position;
//                Vector3 targetPos = boneWrist.position + relativePos;
//                Vector3 finalPos = Vector3.Lerp(tip.position, targetPos, fingerPositionSyncWeight);
//                if (preventBoneStretching) finalPos = fingerBonesList[f][2].position + (finalPos - fingerBonesList[f][2].position).normalized * initialBoneLengths[f][2];
//                tip.position = finalPos;
//            }
//        }
//    }

//    bool CheckSpheresAreValid()
//    {
//        if (distinctSpheres[0] == null || distinctSpheres[5] == null) return false;
//        return Vector3.Distance(distinctSpheres[0].position, distinctSpheres[5].position) > 0.01f;
//    }

//    void UpdateDriverSpheres(HandData data)
//    {
//        for (int i = 0; i < 21; i++)
//        {
//            distinctSpheres[i].position = data.joint_positions[i].ToUnity();
//            // [Fix] Respect the debug flag
//            //if (distinctSpheres[i].gameObject.activeSelf != showDriverSpheres)
//            //    distinctSpheres[i].gameObject.SetActive(showDriverSpheres);
//        }
//    }

//    void CreateDriverSpheres()
//    {
//        GameObject root = new GameObject($"HiddenDriver_Hand{handIndex}");
//        root.transform.SetParent(this.transform);
//        for (int i = 0; i < 21; i++)
//        {
//            GameObject sp = customSpherePrefab ? Instantiate(customSpherePrefab) : GameObject.CreatePrimitive(PrimitiveType.Sphere);
//            sp.transform.SetParent(root.transform);
//            sp.name = $"Driver_{i}";
//            sp.transform.localScale = Vector3.one * 0.015f;
//            if (!customSpherePrefab && sp.TryGetComponent<Collider>(out var c)) Destroy(c);
//            sp.SetActive(false);
//            distinctSpheres[i] = sp.transform;
//        }
//    }

//    void SetupBoneHierarchy()
//    {
//        fingerBonesList = new Transform[][]
//        {
//            new Transform[] { thumbCMC, thumbMCP, thumbIP, thumbTip },
//            new Transform[] { indexMCP, indexPIP, indexDIP, indexTip },
//            new Transform[] { middleMCP, middlePIP, middleDIP, middleTip },
//            new Transform[] { ringMCP, ringPIP, ringDIP, ringTip },
//            new Transform[] { pinkyMCP, pinkyPIP, pinkyDIP, pinkyTip }
//        };

//        initialBoneLengths = new float[5][];
//        for (int i = 0; i < 5; i++) initialBoneLengths[i] = new float[4];

//        fingerSphereIndices = new int[][]
//        {
//            new int[] { 1, 2, 3, 4 },
//            new int[] { 5, 6, 7, 8 },
//            new int[] { 9, 10, 11, 12 },
//            new int[] { 13, 14, 15, 16 },
//            new int[] { 17, 18, 19, 20 }
//        };
//    }

//    void OnGUI()
//    {
//        float yPos = 10 + (handIndex * 220);
//        GUILayout.BeginArea(new Rect(10, yPos, 400, 250));
//        GUILayout.Box($"Hand: {(handIndex == 0 ? "RIGHT" : "LEFT")}");

//        GUILayout.BeginVertical("box");
//        if (isCountingDown)
//        {
//            GUI.color = Color.cyan;
//            GUILayout.Label($"GET READY: <size=30>{Mathf.CeilToInt(currentDelayTimer)}</size>");
//            GUILayout.Label("Pose: FLAT HAND (Recommended)");
//            GUI.color = Color.white;
//        }
//        else if (isCalibrating)
//        {
//            GUI.color = Color.yellow;
//            GUILayout.Label("CALIBRATING...");
//            GUI.color = Color.white;
//        }
//        else
//        {
//            GUILayout.Label($"Calibrated: {(isInitialized ? "<color=lime>YES</color>" : "<color=red>NO</color>")}");
//        }
//        GUILayout.EndVertical();

//        if (GUILayout.Button("Start Calibration (Space)")) PreStartCalibration();

//        // [Feature]
//        swapHandData = GUILayout.Toggle(swapHandData, "Fix: Swap Left/Right Data");
//        autoAlignToWrist = GUILayout.Toggle(autoAlignToWrist, "Auto Align to Wrist (Snap)");

//        GUILayout.EndArea();
//    }

//    void OnDrawGizmos()
//    {
//        if (!Application.isPlaying) return;
//        if (distinctSpheres[0] != null && distinctSpheres[5] != null)
//        {
//            Gizmos.color = Color.red;
//            Gizmos.DrawLine(distinctSpheres[0].position, distinctSpheres[5].position);
//        }
//    }
//}



using HTON.Core;//1670
using UnityEngine;

/// <summary>
/// 通用型手部骨骼重定向 (Universal Hand Bone Retargeting) - User Preferred Ver.
/// 特點：
/// 1. Auto Align 預設開啟，解決無法吸附手腕的問題。
/// 2. Live Snap: 倒數時模型就會吸附，方便對位。
/// 3. Swap Hand: 預留左右手互換開關。
/// </summary>
public class HandBoneRetargeting : MonoBehaviour
{
    public enum CalibrationType
    {
        FlatHand,   // 標準手刀
        RelaxedHand // 放鬆姿勢
    }

    [Header("Data Source")]
    public HTONManager sourceManager;
    public HandCalibrator linkedCalibrator; // [New Link]
    [Tooltip("0 = Right Hand, 1 = Left Hand")]
    public int handIndex = 0;
    [Tooltip("解決左右手數據顛倒問題")]
    public bool swapHandData = false; // [Added Feature]

    [Header("Calibration Mode")]
    public CalibrationType calibrationPose = CalibrationType.FlatHand;

    [Header("***是否要校正***")]
    public bool IsCalibrator = true;

    [Header("Retargeting Settings")]
    public bool syncRootPosition = true;
    public bool syncFingerPositions = true;
    [Range(0f, 1f)]
    public float fingerPositionSyncWeight = 0.5f;
    public bool preventBoneStretching = true;

    [Tooltip("【重要】開啟此項，校正後手會自動吸附到黃球位置")]
    public static bool autoAlignToWrist = true; // [Changed Default to TRUE]

    public bool autoScaleModel = true; // [Changed Default to TRUE]
    [Range(0.01f, 1000f)]
    public float handScaleCorrection = 1.0f;
    public bool preciseBoneFitting = false;
    public bool invertAnimation = false;
    [Range(0f, 1f)]
    public float middleFingerInfluence = 1.0f;

    public Vector3 globalRotationOffset = Vector3.zero;
    public Vector3 wristPivotOffset = Vector3.zero;
    public bool useMiddleFingerAsAnchor = false;
    public bool recalibrate = false;

    [Header("Calibration Settings")]
    public float startDelaySeconds = 3.0f;
    public int calibrationSampleFrames = 60;
    public bool manualCalibrationOnly = true;

    // --- Internal ---
    private Transform[] distinctSpheres = new Transform[21];
    private Transform[][] fingerBonesList;
    private int[][] fingerSphereIndices;
    private float[][] initialBoneLengths;
    private Quaternion[] boneRotationOffsets = new Quaternion[21];

    private Vector3 initialModelPos;
    private Vector3 initialDriverPos;
    private Vector3 initialDriverAnchorPos;
    private Vector3 initialModelScale;

    private bool isInitialized = false;
    private bool isCountingDown = false;
    private float currentDelayTimer = 0f;
    private bool isCalibrating = false;
    private int sampleCounter = 0;
    public static bool closeHandBall = false;

    private Vector3 sumWristPos = Vector3.zero;
    private Vector3 sumMiddleMCPPos = Vector3.zero;
    private Vector3 sumPalmForward = Vector3.zero;
    private Vector3 sumPalmNormal = Vector3.zero;
    private Vector3[] sumFingerDirs = new Vector3[15];

    [Header("Model Bone References")]
    public Transform modelRoot;
    public Transform boneWrist;
    public Transform pospara;
    [Header("Fingers")]
    public Transform thumbCMC; public Transform thumbMCP; public Transform thumbIP; public Transform thumbTip;
    public Transform indexMCP; public Transform indexPIP; public Transform indexDIP; public Transform indexTip;
    public Transform middleMCP; public Transform middlePIP; public Transform middleDIP; public Transform middleTip;
    public Transform ringMCP; public Transform ringPIP; public Transform ringDIP; public Transform ringTip;
    public Transform pinkyMCP; public Transform pinkyPIP; public Transform pinkyDIP; public Transform pinkyTip;

    [Header("Debug")]
    public GameObject customSpherePrefab;
    private bool showDriverSpheres;
    [Header("自動吸附相關")]
    private Vector3 manualPositionOffset, manualPositionOffsetForModel = Vector3.zero;



    [Header("定位器"), SerializeField]
    public Transform Ration;
    private Vector3 _lastRationPos;



    void Start()
    {
        //PlayerPrefs.DeleteAll();
        CreateDriverSpheres();
        SetupBoneHierarchy();

        //if (!IsCalibrator)
        //{
        //    PreStartCalibration();


        //}


        //-------讀檔--------
        string prefix = $"Hand_{handIndex}_";
        if (PlayerPrefs.HasKey(prefix + "HasSavedData") && PlayerPrefs.GetInt(prefix + "HasSavedData") == 1)
        {
            Debug.Log($"[Calibration] Loaded PlayerPrefs saved data for Hand {handIndex}.");

            // 讀取 Vector3: Scale
            initialModelScale = new Vector3(
                PlayerPrefs.GetFloat(prefix + "ScaleX"),
                PlayerPrefs.GetFloat(prefix + "ScaleY"),
                PlayerPrefs.GetFloat(prefix + "ScaleZ")
            );

            // 讀取 Vector3: Position
            initialModelPos = new Vector3(
                PlayerPrefs.GetFloat(prefix + "PosX"),
                PlayerPrefs.GetFloat(prefix + "PosY"),
                PlayerPrefs.GetFloat(prefix + "PosZ")

            );
            initialDriverAnchorPos = new Vector3(
                PlayerPrefs.GetFloat(prefix + "AnchorX"),
                PlayerPrefs.GetFloat(prefix + "AnchorY"),
                PlayerPrefs.GetFloat(prefix + "AnchorZ")
            );
            // 讀取 Quaternion[]
            for (int i = 0; i < 21; i++)
            {
                boneRotationOffsets[i] = new Quaternion(
                    PlayerPrefs.GetFloat(prefix + $"Bone_{i}_X"),
                    PlayerPrefs.GetFloat(prefix + $"Bone_{i}_Y"),
                    PlayerPrefs.GetFloat(prefix + $"Bone_{i}_Z"),
                    PlayerPrefs.GetFloat(prefix + $"Bone_{i}_W")
                );
            }
            if (autoScaleModel && modelRoot) modelRoot.localScale = initialModelScale;

            isInitialized = true; // ✨ 完美！直接套用上次的紀錄開始遊戲
        }
        else
        {
            Debug.Log($"[Calibration] No saved data found for Hand {handIndex}. Waiting for spacebar.");
        }



        if (modelRoot) initialModelScale = modelRoot.localScale;
    }
    
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Space) /*||
            (handIndex == 0 && Input.GetKeyDown(KeyCode.R)) ||
            (handIndex == 1 && Input.GetKeyDown(KeyCode.L))*/)
        {
            HandCalibrator.FileLose = true;
            autoAlignToWrist = true;
            PreStartCalibration();
        }

        //Debug.LogWarning($"autoAlignToWrist={autoAlignToWrist}");

        // --- 👇 新增加的熱鍵邏輯 👇 ---
        //if (Input.GetKeyDown(KeyCode.A))
        //{
        //    autoAlignToWrist = false;

        //    // 當關閉吸附的瞬間，計算並記下你 3D 皮套跟真實追蹤球現在差了多遠
        //    //if (!autoAlignToWrist && boneWrist != null && distinctSpheres[0] != null)
        //    //{
        //    //    manualPositionOffset = boneWrist.position - distinctSpheres[0].position;
        //    //}
        //    if (!autoAlignToWrist && boneWrist != null && distinctSpheres[0] != null)
        //    {
        //        manualPositionOffset = boneWrist.position - distinctSpheres[0].position;
        //    }
                

        //    // 2. 把這個移動差，直接加上去目前皮套的位置 (不管它被你拖去了哪裡)

        //    //Debug.Log("按下A");
        //}
        // --- 👆 新增加的熱鍵邏輯 👆 -


        {
            Vector3 redBallDelta = distinctSpheres[0].position - manualPositionOffsetForModel;

            // B. 來自 Ration 的位移，目前是錯的
            Vector3 rationDelta = -Ration.position + _lastRationPos;

            // 疊加兩者的力量
            pospara.position += (redBallDelta + rationDelta);

            // 存回各自的基準點
            manualPositionOffsetForModel = distinctSpheres[0].position;
            _lastRationPos = Ration.position;
        }

        if (recalibrate)
        {
            recalibrate = false;
            StartCalibrationImmediate();
        }

        if (isCountingDown)
        {
            currentDelayTimer -= Time.deltaTime;
            if (currentDelayTimer <= 0)
            {
                isCountingDown = false;
                StartCalibrationImmediate();
            }
        }
    }

    void LateUpdate()
    {
        if (sourceManager == null || modelRoot == null) return;

        // Swap Logic
        int targetIndex = handIndex;
        if (swapHandData) targetIndex = (handIndex == 0) ? 1 : 0;

        HandData data = (targetIndex == 0) ? sourceManager.rightHandData : sourceManager.leftHandData;

        if (!data.is_tracked) return;

        UpdateDriverSpheres(data);

        if (isCountingDown && boneWrist != null && autoAlignToWrist)
        {
            // 1. Position Snap
            boneWrist.position = distinctSpheres[0].position + wristPivotOffset;

            // 2. [New Feature] Vector Alignment Preview
            // 讓手指在倒數時就視覺上對齊球體方向
            AlignFingersToSpheres_Preview();
        }

        if (isCalibrating)
        {
            ProcessCalibrationStep();
            return;
        }

        if (!isInitialized && !manualCalibrationOnly)
        {
            if (CheckSpheresAreValid()) StartCalibrationImmediate();
        }

        if (isInitialized)
        {
            ApplyRetargeting();
        }
    }

    // [New Feature] 讓手指在校正/倒數時 "視覺對齊" 球體向量 (不改變數據，僅預覽)
    void AlignFingersToSpheres_Preview()
    {
        for (int f = 0; f < 5; f++)
        {
            for (int b = 0; b < 3; b++)
            {
                Transform bone = fingerBonesList[f][b];
                Transform child = fingerBonesList[f][b + 1];
                if (bone == null || child == null) continue;

                int startNode = fingerSphereIndices[f][b];
                int endNode = fingerSphereIndices[f][b + 1];
                if (distinctSpheres[startNode] == null || distinctSpheres[endNode] == null) continue;

                Vector3 boneDir = (child.position - bone.position).normalized;
                Vector3 driverDir = (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;

                // 計算將骨骼向量旋轉到球體向量所需的旋轉
                Quaternion alignRot = Quaternion.FromToRotation(boneDir, driverDir);
                bone.rotation = alignRot * bone.rotation;
            }
        }
    }

    void PreStartCalibration()
    {
        currentDelayTimer = startDelaySeconds;
        isCountingDown = true;
        isCalibrating = false;

        Debug.Log($"[Calibration] Countdown Started: {startDelaySeconds}s");
    }

    void StartCalibrationImmediate()
    {
        if (!CheckSpheresAreValid())
        {
            isCountingDown = false;
            return;
        }

        // [User Request] Snap First
        if (autoAlignToWrist && modelRoot != null && boneWrist != null)
        {
            Vector3 targetPos = distinctSpheres[0].position + wristPivotOffset;
            Vector3 currentPos = boneWrist.position;
            Vector3 delta = targetPos - currentPos;
            modelRoot.position += delta;
            initialModelPos = boneWrist.position;

            // [New] Apply the preview alignment permanently for the capture frame
            AlignFingersToSpheres_Preview();
        }

        isCalibrating = true;
        sampleCounter = 0;
        sumWristPos = Vector3.zero;
        sumMiddleMCPPos = Vector3.zero;
        sumPalmForward = Vector3.zero;
        sumPalmNormal = Vector3.zero;
        for (int i = 0; i < 15; i++) sumFingerDirs[i] = Vector3.zero;

        Debug.Log("Capturing...");
    }

    void ProcessCalibrationStep()
    {
        if (!CheckSpheresAreValid()) return;

        sumWristPos += distinctSpheres[0].position;
        if (distinctSpheres[9] != null) sumMiddleMCPPos += distinctSpheres[9].position;

        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
        Vector3 vMiddle = (distinctSpheres[9].position - distinctSpheres[0].position).normalized;

        Vector3 palmNormal;
        if (handIndex == 0) palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
        else palmNormal = Vector3.Cross(vPinky, vIndex).normalized;

        if (invertAnimation) palmNormal = -palmNormal;
        if (palmNormal.sqrMagnitude < 0.1f) palmNormal = Vector3.up;

        Vector3 palmForward = Vector3.Slerp((vIndex + vPinky).normalized, vMiddle, middleFingerInfluence);
        Vector3.OrthoNormalize(ref palmForward, ref palmNormal);

        sumPalmForward += palmForward;
        sumPalmNormal += palmNormal;

        // Finger Dirs
        int dirIndex = 0;
        for (int f = 0; f < 5; f++)
        {
            for (int b = 0; b < 3; b++)
            {
                int startNode = fingerSphereIndices[f][b];
                int endNode = fingerSphereIndices[f][b + 1];
                sumFingerDirs[dirIndex] += (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;
                dirIndex++;
            }
        }

        sampleCounter++;
        if (sampleCounter >= calibrationSampleFrames) FinishCalibration();
    }

    void FinishCalibration()
    {
        float n = (float)sampleCounter;
        Vector3 avgWristPos = sumWristPos / n;
        Vector3 avgMiddleMCPPos = sumMiddleMCPPos / n;
        Vector3 avgPalmForward = sumPalmForward.normalized;
        Vector3 avgPalmNormal = sumPalmNormal.normalized;
        Vector3.OrthoNormalize(ref avgPalmForward, ref avgPalmNormal);
        Vector3 avgPalmSide = Vector3.Cross(avgPalmNormal, avgPalmForward).normalized;

        // 1. Scale Logic
        if (autoScaleModel)//0223關閉自動調整大小
        {
            /*// Priority 1: Use Linked Calibrator Scale (Most Accurate)
            if (linkedCalibrator != null && linkedCalibrator.IsCalibrated)
            {
                float calibScale = linkedCalibrator.calculatedScale;
                modelRoot.localScale = initialModelScale * calibScale;
                initialModelScale = modelRoot.localScale;
                Debug.Log($"[Auto Scale] Synced with HandCalibrator: {calibScale}x");
            }
            // Priority 2: Use Bone/Driver Distance Ratio (Fallback)
            else if (!preciseBoneFitting && modelRoot != null && middleMCP != null)
            {
                float driverLen = Vector3.Distance(avgWristPos, avgMiddleMCPPos);
                if (initialModelScale.sqrMagnitude < 0.001f) initialModelScale = modelRoot.localScale;
                modelRoot.localScale = initialModelScale;

                float modelLen = Vector3.Distance(boneWrist.position, middleMCP.position);

                if (modelLen > 0.001f)
                {
                    float scaleRatio = driverLen / modelLen;
                    Vector3 s = modelRoot.localScale;
                    Vector3 newScale = new Vector3(
                        Mathf.Sign(s.x) * Mathf.Abs(s.x * scaleRatio),
                        Mathf.Sign(s.y) * Mathf.Abs(s.y * scaleRatio),
                        Mathf.Sign(s.z) * Mathf.Abs(s.z * scaleRatio)
                    );
                    modelRoot.localScale = newScale;
                    initialModelScale = newScale;
                    Debug.Log($"[Auto Scale] Applied Ratio: {scaleRatio}");
                }
            }*/
        }

        // 2. Wrist Calibration
        if (boneWrist)
        {
            Quaternion driverWristRot = Quaternion.LookRotation(avgPalmForward, avgPalmNormal);
            boneRotationOffsets[0] = Quaternion.Inverse(driverWristRot) * boneWrist.rotation;

            initialDriverPos = avgWristPos;
            initialDriverAnchorPos = useMiddleFingerAsAnchor ? avgMiddleMCPPos : avgWristPos;

            if (autoAlignToWrist)
            {
                initialModelPos = initialDriverPos;
                boneWrist.position = initialModelPos;
            }
            else
            {
                initialModelPos = boneWrist.position;
            }
        }

        // 3. Finger Calibration [Refined Vector Alignment]
        int dirIndex = 0;
        for (int f = 0; f < 5; f++)
        {
            for (int b = 0; b < 3; b++)
            {
                Transform bone = fingerBonesList[f][b];
                Transform childBone = fingerBonesList[f][b + 1];

                if (bone != null)
                {
                    Vector3 avgDir = sumFingerDirs[dirIndex].normalized;
                    if (childBone != null) initialBoneLengths[f][b] = Vector3.Distance(bone.position, childBone.position);

                    // Use standard LookRotation logic to capture the rotational frame difference
                    // This relies on the "Snap Preview" having aligned them roughly, or just standard diff
                    Quaternion driverRot;
                    if (f == 0) driverRot = Quaternion.LookRotation(avgDir, avgPalmNormal);
                    else driverRot = Quaternion.LookRotation(avgDir, avgPalmSide);

                    boneRotationOffsets[fingerSphereIndices[f][b]] = Quaternion.Inverse(driverRot) * bone.rotation;
                }
                dirIndex++;
            }
        }

        isCalibrating = false;
        isInitialized = true;
        Debug.Log("[Calibration] Finished.");//校正完成
        closeHandBall = true;

        //-----儲存-------
        string prefix = $"Hand_{handIndex}_";

        // 儲存 Vector3: Scale (Model Scale)
        PlayerPrefs.SetFloat(prefix + "ScaleX", initialModelScale.x);
        PlayerPrefs.SetFloat(prefix + "ScaleY", initialModelScale.y);
        PlayerPrefs.SetFloat(prefix + "ScaleZ", initialModelScale.z);

        // 儲存 Vector3: Position (Initial Model Pos)
        PlayerPrefs.SetFloat(prefix + "PosX", initialModelPos.x);
        PlayerPrefs.SetFloat(prefix + "PosY", initialModelPos.y);
        PlayerPrefs.SetFloat(prefix + "PosZ", initialModelPos.z);
        PlayerPrefs.SetFloat(prefix + "AnchorX", initialDriverAnchorPos.x);
        PlayerPrefs.SetFloat(prefix + "AnchorY", initialDriverAnchorPos.y);
        PlayerPrefs.SetFloat(prefix + "AnchorZ", initialDriverAnchorPos.z);

        // 儲存 Quaternion[]: 第 0~20 根骨頭的旋轉矩陣
        for (int i = 0; i < 21; i++)
        {
            PlayerPrefs.SetFloat(prefix + $"Bone_{i}_X", boneRotationOffsets[i].x);
            PlayerPrefs.SetFloat(prefix + $"Bone_{i}_Y", boneRotationOffsets[i].y);
            PlayerPrefs.SetFloat(prefix + $"Bone_{i}_Z", boneRotationOffsets[i].z);
            PlayerPrefs.SetFloat(prefix + $"Bone_{i}_W", boneRotationOffsets[i].w);
        }
        PlayerPrefs.SetInt(prefix + "HasSavedData", 1); // 標記為已有存檔
        PlayerPrefs.Save(); // 強制寫入硬碟
        Debug.Log($"[Calibration] Auto-saved tracking data to PlayerPrefs for Hand {handIndex}.");

        GetComponent<HandCalibrator>().GetRegFile();
        

    }

    void ApplyRetargeting()
    {
        // A. Scale (Persistent & Synced)
        if (autoScaleModel && initialModelScale.sqrMagnitude > 0.001f)
        {
            float currentScale = handScaleCorrection;
            // [Fix] Real-time sync with Calibrator
            if (linkedCalibrator != null && linkedCalibrator.IsCalibrated)
            {
                currentScale *= linkedCalibrator.calculatedScale;
            }
            modelRoot.localScale = initialModelScale * currentScale;
        }

        Vector3 vIndex = (distinctSpheres[5].position - distinctSpheres[0].position).normalized;
        Vector3 vPinky = (distinctSpheres[17].position - distinctSpheres[0].position).normalized;
        Vector3 vMiddle = (distinctSpheres[9].position - distinctSpheres[0].position).normalized;

        Vector3 palmNormal;
        if (handIndex == 0) palmNormal = Vector3.Cross(vIndex, vPinky).normalized;
        else palmNormal = Vector3.Cross(vPinky, vIndex).normalized;

        if (invertAnimation) palmNormal = -palmNormal;
        if (palmNormal.sqrMagnitude < 0.1f) palmNormal = Vector3.up;

        Vector3 palmForward = Vector3.Slerp((vIndex + vPinky).normalized, vMiddle, middleFingerInfluence);
        Vector3.OrthoNormalize(ref palmForward, ref palmNormal);
        Vector3 palmSide = Vector3.Cross(palmNormal, palmForward).normalized;

        Quaternion manualOffsetRot = Quaternion.Euler(globalRotationOffset);

        if (boneWrist)
        {
            if (syncRootPosition)
            {
                //Vector3 currentDriverAnchor = (useMiddleFingerAsAnchor && distinctSpheres[9] != null) ? distinctSpheres[9].position : distinctSpheres[0].position;
                //Vector3 delta = currentDriverAnchor - initialDriverAnchorPos;
                //boneWrist.position = initialModelPos + delta + wristPivotOffset;
                // --- 👇 替換成這段會聽熱鍵話的邏輯 👇 ---
                if (autoAlignToWrist)
                {
                    // [開啟吸附模式]
                    // 乖乖跑到校正好的原點位置
                    Vector3 currentDriverAnchor = (useMiddleFingerAsAnchor && distinctSpheres[9] != null) ? distinctSpheres[9].position : distinctSpheres[0].position;
                    Vector3 delta = currentDriverAnchor - initialDriverAnchorPos;
                    boneWrist.position = initialModelPos + delta + wristPivotOffset;

                    // 為了待會一旦解除吸附，這行隨時保持更新「最後一次的紅球位置」
                    manualPositionOffset = distinctSpheres[0].position;
                }
                //else
                //{
                //    // [關閉吸附模式 (自由拉扯模式)]
                //    // 1. 算出從上一幀到現在，真實紅球在宇宙中移動了多遠？
                //    Vector3 frameDeltaMove = distinctSpheres[0].position - manualPositionOffset;

                //    // 2. 把這個移動差，直接加上去目前皮套的位置 (不管它被你拖去了哪裡)
                //    boneWrist.position += frameDeltaMove;

                //    // 3. 把現在紅球的位置記起來，當作下一幀算差距的基準
                //    manualPositionOffset = distinctSpheres[0].position;
                //}
                else
                {
                    //1.算出從上一幀到現在，真實紅球在宇宙中移動了多遠？
                    Vector3 frameDeltaMove = distinctSpheres[0].position - manualPositionOffset;

                    // 2. 把這個移動差，直接加上去目前皮套的位置 (不管它被你拖去了哪裡)
                    boneWrist.position += frameDeltaMove;

                    // 3. 把現在紅球的位置記起來，當作下一幀算差距的基準
                    manualPositionOffset = distinctSpheres[0].position;


                    //****上是手模，下是定位器與手關係點****

                    

                    // A. 來自紅球的位移
                    //Vector3 redBallDelta = distinctSpheres[0].position - manualPositionOffsetForModel;

                    //// B. 來自 Ration 的位移
                    //Vector3 rationDelta = Ration.position - _lastRationPos;

                    //// 疊加兩者的力量
                    //pospara.position += (redBallDelta + rationDelta);

                    //// 存回各自的基準點
                    //manualPositionOffsetForModel = distinctSpheres[0].position;
                    //_lastRationPos = Ration.position;


                }

            }
        

            if (palmForward.sqrMagnitude > 0.01f)
            {
                Quaternion driverWristRot = Quaternion.LookRotation(palmForward, palmNormal);
                boneWrist.rotation = driverWristRot * boneRotationOffsets[0] * manualOffsetRot;
            }
        }

        for (int f = 0; f < 5; f++)
        {
            for (int b = 0; b < 3; b++)
            {
                Transform bone = fingerBonesList[f][b];
                if (bone == null) continue;

                int startNode = fingerSphereIndices[f][b];
                int endNode = fingerSphereIndices[f][b + 1];
                Vector3 driverDir = (distinctSpheres[endNode].position - distinctSpheres[startNode].position).normalized;

                if (driverDir.sqrMagnitude > 0.001f)
                {
                    Quaternion driverRot;
                    if (f == 0) driverRot = Quaternion.LookRotation(driverDir, palmNormal);
                    else driverRot = Quaternion.LookRotation(driverDir, palmSide);
                    bone.rotation = driverRot * boneRotationOffsets[startNode];
                }

                if ((b > 0 || (b == 0 && syncFingerPositions)) && fingerPositionSyncWeight > 0.001f && boneWrist != null)
                {
                    Vector3 relativePos = distinctSpheres[startNode].position - distinctSpheres[0].position;
                    Vector3 targetPos = boneWrist.position + relativePos;
                    Vector3 finalPos = Vector3.Lerp(bone.position, targetPos, fingerPositionSyncWeight);
                    if (preventBoneStretching && b > 0)
                    {
                        Transform parent = fingerBonesList[f][b - 1];
                        if (parent) finalPos = parent.position + (finalPos - parent.position).normalized * initialBoneLengths[f][b - 1];
                    }
                    bone.position = finalPos;
                }
            }
            Transform tip = fingerBonesList[f][3];
            if (tip && syncFingerPositions && fingerPositionSyncWeight > 0.001f && boneWrist != null)
            {
                int tipNode = fingerSphereIndices[f][3];
                Vector3 relativePos = distinctSpheres[tipNode].position - distinctSpheres[0].position;
                Vector3 targetPos = boneWrist.position + relativePos;
                Vector3 finalPos = Vector3.Lerp(tip.position, targetPos, fingerPositionSyncWeight);
                if (preventBoneStretching) finalPos = fingerBonesList[f][2].position + (finalPos - fingerBonesList[f][2].position).normalized * initialBoneLengths[f][2];
                tip.position = finalPos;
            }
        }
    }

    bool CheckSpheresAreValid()
    {
        if (distinctSpheres[0] == null || distinctSpheres[5] == null) return false;
        return Vector3.Distance(distinctSpheres[0].position, distinctSpheres[5].position) > 0.01f;
    }

    void UpdateDriverSpheres(HandData data)
    {
        for (int i = 0; i < 21; i++)
        {
            distinctSpheres[i].position = data.joint_positions[i].ToUnity();
            // [Fix] Respect the debug flag
            if (distinctSpheres[i].gameObject.activeSelf != showDriverSpheres)
                distinctSpheres[i].gameObject.SetActive(showDriverSpheres);
        }
    }

    void CreateDriverSpheres()
    {
        GameObject root = new GameObject($"HiddenDriver_Hand{handIndex}");
        root.transform.SetParent(this.transform);
        for (int i = 0; i < 21; i++)
        {
            GameObject sp = customSpherePrefab ? Instantiate(customSpherePrefab) : GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sp.transform.SetParent(root.transform);
            sp.name = $"Driver_{i}";
            sp.transform.localScale = Vector3.one * 0.015f;
            if (!customSpherePrefab && sp.TryGetComponent<Collider>(out var c)) Destroy(c);
            sp.SetActive(false);
            distinctSpheres[i] = sp.transform;
        }
    }

    void SetupBoneHierarchy()
    {
        fingerBonesList = new Transform[][]
        {
            new Transform[] { thumbCMC, thumbMCP, thumbIP, thumbTip },
            new Transform[] { indexMCP, indexPIP, indexDIP, indexTip },
            new Transform[] { middleMCP, middlePIP, middleDIP, middleTip },
            new Transform[] { ringMCP, ringPIP, ringDIP, ringTip },
            new Transform[] { pinkyMCP, pinkyPIP, pinkyDIP, pinkyTip }
        };

        initialBoneLengths = new float[5][];
        for (int i = 0; i < 5; i++) initialBoneLengths[i] = new float[4];

        fingerSphereIndices = new int[][]
        {
            new int[] { 1, 2, 3, 4 },
            new int[] { 5, 6, 7, 8 },
            new int[] { 9, 10, 11, 12 },
            new int[] { 13, 14, 15, 16 },
            new int[] { 17, 18, 19, 20 }
        };
    }

    void OnGUI()
    {
        float yPos = 10 + (handIndex * 220);
        GUILayout.BeginArea(new Rect(10, yPos, 400, 250));
        GUILayout.Box($"Hand: {(handIndex == 0 ? "RIGHT" : "LEFT")}");

        GUILayout.BeginVertical("box");
        if (isCountingDown)
        {
            GUI.color = Color.cyan;
            GUILayout.Label($"GET READY: <size=30>{Mathf.CeilToInt(currentDelayTimer)}</size>");
            GUILayout.Label("Pose: FLAT HAND (Recommended)");
            GUI.color = Color.white;
        }
        else if (isCalibrating)
        {
            GUI.color = Color.yellow;
            GUILayout.Label("CALIBRATING...");
            GUI.color = Color.white;
        }
        else
        {
            GUILayout.Label($"Calibrated: {(isInitialized ? "<color=lime>YES</color>" : "<color=red>NO</color>")}");
        }
        GUILayout.EndVertical();

        if (GUILayout.Button("Start Calibration (Space)")) PreStartCalibration();

        // [Feature]
        swapHandData = GUILayout.Toggle(swapHandData, "Fix: Swap Left/Right Data");
        autoAlignToWrist = GUILayout.Toggle(autoAlignToWrist, "Auto Align to Wrist (Snap)");

        GUILayout.EndArea();
    }

    void OnDrawGizmos()
    {
        if (!Application.isPlaying) return;
        if (distinctSpheres[0] != null && distinctSpheres[5] != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawLine(distinctSpheres[0].position, distinctSpheres[5].position);
        }
    }
}
