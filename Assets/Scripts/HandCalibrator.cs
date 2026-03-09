//using System.Collections.Generic;
//using UnityEngine;

//namespace HTON.Core
//{
//    /// <summary>
//    /// [HTON] 手部追蹤校正器 (True 4-Point Calibration)
//    /// 負責將 Tracker Space 轉換為 World Space。
//    /// 使用 4 點平均基準法 (Basis Average) 來減少單點誤差。
//    /// </summary>
//    public class HandCalibrator : MonoBehaviour
//    {
//        [Header("Hand Setup")]
//        [Tooltip("Right Hand = 0, Left Hand = 1")]
//        public int handID = 0; // Default Right

//        [Header("Configuration")]
//        [Tooltip("按順序: Origin, X-Axis, Z-Axis, Check")]
//        public Transform[] virtualAnchors;
//        public bool autoScale = false; // Default: Manual Scale (for MM)
//        public float manualScale = 1000.0f; // Default: 1000x for Meter -> Millimeter

//        [Header("Controls")]
//        public KeyCode calibrationKey = KeyCode.C;
//        public bool showGUI = true;

//        [Header("Debug Status")]
//        public bool IsCalibrated = false;
//        public int currentStep = 0; // 0, 1, 2, 3
//        public float calculatedScale = 1.0f; // New Debug Field

//        // --- 內部狀態 ---
//        // 變換矩陣: P_world = Matrix * P_tracker
//        private Matrix4x4 calibrationMatrix = Matrix4x4.identity;
//        private List<Vector3> recordedTrackerPoints = new List<Vector3>();
//        private Vector3 _lastRawWristPos; // 用於按下按鍵時記錄
//        private bool _isTracking = false; // 用於 UI 顯示

//        /// <summary>
//        /// 記錄當前手腕位置作為校正點
//        /// 順序建議: 
//        /// 0: 左下 (Bottom-Left)
//        /// 1: 右下 (Bottom-Right)
//        /// 2: 左上 (Top-Left)
//        /// 3: 右上 (Top-Right)
//        /// 2: 左上 (Top-Left)
//        /// 3: 右上 (Top-Right)
//        /// </summary>

//        private void Start()
//        {
//            // [Fix] User Requirement: Force 1000x Scale (Millimeter Mode)
//            // overriding any Inspector settings on startup.
//            autoScale = false;
//            //manualScale = 1000.0f;
//            Debug.LogWarning("[HandCalibrator] FORCED SCALE TO 1000x (Millimeter Mode). Auto-Scale Disabled.");
//        }

//        public void RecordPoint(Vector3 rawWristPos)
//        {
//            if (virtualAnchors == null || virtualAnchors.Length < 4)
//            {
//                Debug.LogError("[HandCalibrator] 需要設定 4 個 Virtual Anchors 才能進行 4 點校正!");
//                return;
//            }

//            if (currentStep >= 4)
//            {
//                Debug.Log("[HandCalibrator] Calibration already done (4 points recorded). Clear to restart.");
//                return;
//            }

//            // Validation: Ensure point is not Zero (Tracking Loss)
//            if (rawWristPos.sqrMagnitude < 0.001f)
//            {
//                Debug.LogWarning("[HandCalibrator] Point is (0,0,0)! Tracking might be lost. Ignored.");
//                return;
//            }

//            // Validation: Ensure point is distinct
//            if (currentStep > 0)
//            {
//                foreach (var p in recordedTrackerPoints)
//                {
//                    if (Vector3.Distance(rawWristPos, p) < 0.05f) // 5cm
//                    {
//                        Debug.LogWarning($"[HandCalibrator] Point too close to previous points! Distance: {Vector3.Distance(rawWristPos, p):F4}");
//                        return; // Ignore this press
//                    }
//                }
//            }

//            recordedTrackerPoints.Add(rawWristPos);
//            currentStep++;
//            Debug.Log($"[HandCalibrator] Recorded Point {currentStep - 1}: {rawWristPos}");

//            if (currentStep == 4)
//            {
//                ComputeCalibrationMatrix();
//            }
//        }

//        private void ComputeCalibrationMatrix()
//        {
//            // ---------------------------------------------------------
//            // 4 點基準平均法 (Basis Averaging)
//            // 利用第 4 點來平均 X 軸與 Z 軸向量，減少手抖誤差
//            // ---------------------------------------------------------

//            // 1. Tracker Points
//            Vector3 t0 = recordedTrackerPoints[0]; // Bottom-Left
//            Vector3 t1 = recordedTrackerPoints[1]; // Bottom-Right
//            Vector3 t2 = recordedTrackerPoints[2]; // Top-Left
//            Vector3 t3 = recordedTrackerPoints[3]; // Top-Right

//            // Origin
//            Vector3 t_origin = t0;
//            // Average X-Axis: (P1-P0) + (P3-P2)
//            Vector3 t_x = ((t1 - t0).normalized + (t3 - t2).normalized).normalized;
//            // Average Z-Axis: (P2-P0) + (P3-P1)
//            Vector3 t_z_rough = ((t2 - t0).normalized + (t3 - t1).normalized).normalized;
//            // Orthogonalize Y
//            Vector3 t_y = Vector3.Cross(t_z_rough, t_x).normalized; // Y is Up
//            // Recalculate Orthogonal Z
//            Vector3 t_z = Vector3.Cross(t_x, t_y).normalized;

//            // Tracker Orientation -> World Orientation
//            Quaternion rot_t = Quaternion.LookRotation(t_z, t_y);
//            Matrix4x4 mat_t = Matrix4x4.TRS(t_origin, rot_t, Vector3.one);

//            // 2. Virtual Points (From Anchors)
//            Vector3 v0 = virtualAnchors[0].position;
//            Vector3 v1 = virtualAnchors[1].position;
//            Vector3 v2 = virtualAnchors[2].position;
//            Vector3 v3 = virtualAnchors[3].position;

//            Vector3 v_origin = v0;
//            Vector3 v_x = ((v1 - v0).normalized + (v3 - v2).normalized).normalized;
//            Vector3 v_z_rough = ((v2 - v0).normalized + (v3 - v1).normalized).normalized;
//            Vector3 v_y = Vector3.Cross(v_z_rough, v_x).normalized;
//            Vector3 v_z = Vector3.Cross(v_x, v_y).normalized;

//            Quaternion rot_v = Quaternion.LookRotation(v_z, v_y);
//            // Matrix4x4 mat_v = Matrix4x4.TRS(v_origin, rot_v, Vector3.one); // Removed duplicate

//            // 3. Scale Calculation (Auto vs Manual)
//            float scaleFactor = 1.0f;
//            if (autoScale)
//            {
//                float t_dist = Vector3.Distance(t0, t1); // Real Distance (Meters)
//                float v_dist = Vector3.Distance(v0, v1); // Virtual Distance (Unity Units)

//                if (t_dist > 0.01f)
//                {
//                    scaleFactor = v_dist / t_dist;
//                    Debug.Log($"[HandCalibrator] Auto-Scale Calculated: {scaleFactor:F2} (Virtual:{v_dist:F2} / Real:{t_dist:F2})");
//                }
//                else
//                {
//                    Debug.LogWarning("[HandCalibrator] Real distance too small for auto-scale! Defaulting to 1.");
//                }
//            }
//            else
//            {
//                scaleFactor = manualScale;
//            }

//            calculatedScale = scaleFactor; // Update Debug Field

//            // Apply Scale to the Virtual Matrix
//            // We scale the virtual space relative to the tracker space
//            Matrix4x4 mat_v = Matrix4x4.TRS(v_origin, rot_v, Vector3.one * scaleFactor);

//            // 4. Compute Transform M
//            // M * T = V  =>  M = V * Inverse(T)
//            // Note: mat_t has scale 1, so inverse is safe
//            calibrationMatrix = mat_v * mat_t.inverse;

//            IsCalibrated = true;
//            Debug.Log($"[HandCalibrator] 4-Point Calibration Complete! Matrix:\n{calibrationMatrix}");
//        }

//        public void Clear()
//        {
//            IsCalibrated = false;
//            currentStep = 0;
//            recordedTrackerPoints.Clear();
//            calibrationMatrix = Matrix4x4.identity;
//        }

//        private void Update()
//        {
//            if (Input.GetKeyDown(calibrationKey))
//            {
//                if (IsCalibrated)
//                {
//                    Debug.Log("[HandCalibrator] Clearing previous calibration...");
//                    Clear();
//                }
//                else
//                {
//                    // Only record if we have valid data (checked via _isTracking)
//                    if (_isTracking)
//                    {
//                        RecordPoint(_lastRawWristPos);
//                    }
//                    else
//                    {
//                        Debug.LogWarning("[HandCalibrator] Cannot record point: No hand tracked!");
//                    }
//                }
//            }
//        }

//        private void OnGUI()
//        {
//            if (!showGUI) return;

//            // Offset GUI based on Hand ID to avoid overlap
//            float xOffset = (handID == 0) ? 10 : 320;
//            // Background color hint: Right=Green, Left=Yellow
//            Color titleColor = (handID == 0) ? Color.green : Color.yellow;

//            GUILayout.BeginArea(new Rect(xOffset, 10 + (GetHashCode() % 100), 300, 250), GUI.skin.box);

//            GUI.color = titleColor;
//            GUILayout.Label($"<b>{(handID == 0 ? "RIGHT" : "LEFT")} Hand Calibrator</b>");
//            GUI.color = Color.white;

//            if (!_isTracking)
//            {
//                GUI.color = Color.red;
//                GUILayout.Label("Status: NO HAND DETECTED");
//                GUI.color = Color.white;
//                GUILayout.Label("(Please put your hand in view)");
//                GUILayout.EndArea();
//                return;
//            }

//            if (IsCalibrated)
//            {
//                GUI.color = Color.green;
//                GUILayout.Label("Status: CALIBRATED");
//                GUI.color = Color.white;
//                GUILayout.Label($"Press '{calibrationKey}' to Reset");
//                // Debug Matrix
//                // GUILayout.Label($"Matrix Pos: {calibrationMatrix.GetColumn(3)}");
//            }
//            else
//            {
//                GUI.color = Color.cyan;
//                GUILayout.Label($"Status: Recording Step {currentStep}/4");
//                GUI.color = Color.white;

//                string[] stepNames = { "Bottom-Left (Origin)", "Bottom-Right (X-Axis)", "Top-Left (Z-Axis)", "Top-Right (Check)" };
//                string currentInstruction = (currentStep < 4) ? stepNames[currentStep] : "Done";

//                GUILayout.Label($"Action: Move & Press '{calibrationKey}'");
//                GUILayout.Label($"Target: <b>{currentInstruction}</b>");
//            }

//            GUILayout.Space(5);
//            GUILayout.Label($"Raw Wrist: {_lastRawWristPos}");
//            if (IsCalibrated)
//            {
//                // Calculate preview
//                Vector3 preview = _lastRawWristPos;
//                preview = calibrationMatrix.MultiplyPoint3x4(preview);
//                GUILayout.Label($"Calib Wrist: {preview}");
//                GUILayout.Label($"Calib Wrist: {preview}");
//                GUILayout.Label($"Scale: {calculatedScale:F2}x");

//                // [Feature] Runtime Scale Control
//                GUILayout.BeginHorizontal();
//                autoScale = GUILayout.Toggle(autoScale, "Auto Scale");
//                if (!autoScale)
//                {
//                    GUILayout.Label($"Man: {manualScale}");
//                    if (GUILayout.Button("1000x")) manualScale = 1000f;
//                }
//                GUILayout.EndHorizontal();
//            }

//            // Validation Warning
//            if (virtualAnchors == null || virtualAnchors.Length < 4)
//            {
//                GUI.color = Color.red;
//                GUILayout.Label("WARNING: Virtual Anchors Missing!");
//            }
//            else
//            {
//                if (virtualAnchors[0] == null) GUILayout.Label("Error: Anchor 0 is null");
//            }

//            GUILayout.EndArea();
//        }

//        public void ApplyToHandData(ref HandData data)
//        {
//            // Only process data for OUR hand ID
//            if (data.id != handID) return;

//            // Update tracking status for GUI
//            _isTracking = data.is_tracked;

//            if (!data.is_tracked) return;

//            // 0. Capture Raw Position (For Recording & Debug)
//            // Note: HTON_Vector3 -> Unity Vector3
//            _lastRawWristPos = new Vector3(data.wrist_position.x, data.wrist_position.y, data.wrist_position.z);

//            if (!IsCalibrated) return;

//            // Debug Log every 300 frames (approx 5 sec)
//            if (Time.frameCount % 300 == 0 && handID == 0) // Log only for right hand to avoid spam
//            {
//                // Debug.Log($"[HandCalibrator] ApplyToHandData (ID:{data.id}) - Raw: {_lastRawWristPos} -> Calibrated: {calibrationMatrix.MultiplyPoint3x4(_lastRawWristPos)}");
//            }

//            // 1. Wrist
//            ApplyToVector(ref data.wrist_position);

//            if (data.bone_rotations != null)
//            {
//                for (int i = 0; i < data.bone_rotations.Length; i++)
//                    ApplyToQuaternion(ref data.bone_rotations[i]);
//            }

//            if (data.joint_positions != null)
//            {
//                for (int i = 0; i < data.joint_positions.Length; i++)
//                    ApplyToVector(ref data.joint_positions[i]);
//            }

//            if (data.tip_positions != null)
//            {
//                for (int i = 0; i < data.tip_positions.Length; i++)
//                    ApplyToVector(ref data.tip_positions[i]);
//            }
//        }

//        private void ApplyToVector(ref HTON_Vector3 vStruct)
//        {
//            Vector3 v = new Vector3(vStruct.x, vStruct.y, vStruct.z);
//            v = calibrationMatrix.MultiplyPoint3x4(v);
//            vStruct.x = v.x; vStruct.y = v.y; vStruct.z = v.z;
//        }

//        private void ApplyToQuaternion(ref HTON_Quaternion qStruct)
//        {
//            Quaternion q = new Quaternion(qStruct.x, qStruct.y, qStruct.z, qStruct.w);
//            q = calibrationMatrix.rotation * q;
//            qStruct.x = q.x; qStruct.y = q.y; qStruct.z = q.z; qStruct.w = q.w;
//        }
//    }
//}





using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HTON.Core
{
    /// <summary>
    /// [HTON] 手部追蹤校正器 (True 4-Point Calibration)
    /// 負責將 Tracker Space 轉換為 World Space。
    /// 使用 4 點平均基準法 (Basis Average) 來減少單點誤差。
    /// </summary>
    public class HandCalibrator : MonoBehaviour
    {
        [Header("Hand Setup")]
        [Tooltip("Right Hand = 0, Left Hand = 1")]
        public int handID = 0; // Default Right

        [Header("Configuration")]
        [Tooltip("Inspector內綁定維持原意: 0=左下, 1=右下, 2=左上, 3=右上")]
        public Transform[] virtualAnchors;
        public bool autoScale = false; // Default: Manual Scale (for MM)
        public float manualScale = 1000.0f; // Default: 1000x for Meter -> Millimeter

        [Header("Controls")]
        public KeyCode calibrationKey = KeyCode.C;
        public bool showGUI = true;

        [Header("Debug Status")]
        public bool IsCalibrated = false;
        public int currentStep = 0; // 0, 1, 2, 3
        public float calculatedScale = 1.0f; // New Debug Field


        [Header("LoadHandReg")]
        string LeftHandRegPath = @"C:\PVIX_PARA\RealsenseLefthand.reg";
        string RightHandRegPath = @"C:\PVIX_PARA\RealsenseRighthand.reg";


        [Header("GetPoint")]
        //private string[] iPos, jPos, KPos, Cpos;
        string RightHand;
        string LeftHand;

        //變換矩陣
        List<string> resultGroups = new List<string>();//I->J->K->C
        string[] DLLI;
        string[] DLLJ;
        string[] DLLK;
        string[] DLLC;

        [Header("校正點(現實手相對於虛擬定位點)"), SerializeField]
        Transform pospara;
        [Header("校正點(虛擬點位)"), SerializeField]
        Transform vpospara;
        [Header("校正點(真實點位)"), SerializeField]
        Transform posforrealsense;
        private Matrix4x4 alignmentMatrix = Matrix4x4.identity;
        [Header("校正點(手模用)"), SerializeField]
        Transform Wrist;

        // --- 內部狀態 ---
        // 變換矩陣: P_world = Matrix * P_tracker
        private Matrix4x4 calibrationMatrix = Matrix4x4.identity;
        private List<Vector3> recordedTrackerPoints = new List<Vector3>();//4點位置
        private Vector3 _lastRawWristPos; // 用於按下按鍵時記錄
        private bool _isTracking = false; // 用於 UI 顯示
        public List<Vector3> GoToDLLLeftPoint, GoToDLLRightPoint = new List<Vector3>();
        public static bool FileLose = false;
        /// <summary>
        /// 記錄當前手腕位置作為校正點
        /// 順序建議 (ㄈ/冖 字型): 
        /// 0: 左上 (Top-Left)
        /// 1: 右上 (Top-Right)
        /// 2: 右下 (Bottom-Right)
        /// 3: 左下 (Bottom-Left)
        /// </summary>

        private void Start()
        {
            // [Fix] User Requirement: Force 1000x Scale (Millimeter Mode)
            // overriding any Inspector settings on startup.
            autoScale = false;
            //manualScale = 1000.0f;
            //Debug.LogWarning("[HandCalibrator] FORCED SCALE TO 1000x (Millimeter Mode). Auto-Scale Disabled.");


            GetRegFile();


        }


        public void GetRegFile()
        {
            //Debug.LogWarning("有觸發");
            if (/*File.Exists(LeftHandRegPath) && */File.Exists(RightHandRegPath))
            {
                RightHand = File.ReadAllText(RightHandRegPath);
                LeftHand = File.ReadAllText(LeftHandRegPath);
                Debug.Log($"檔案內容:\n左手:{LeftHand}\n右手:{RightHand}");
                //ProcessMatrix(RightHand);
                switch (handID)
                {
                    case 0:
                        ProcessMatrix(RightHand);

                        break;
                    case 1:
                        ProcessMatrix(LeftHand);

                        break;
                }

                DLLI = StringToVector3(resultGroups[0]);//DLLI
                DLLJ = StringToVector3(resultGroups[1]);//DLLJ
                DLLK = StringToVector3(resultGroups[2]);//DLLK
                DLLC = StringToVector3(resultGroups[3]);//DLLC
                FileLose = false;
                //Clear();
            }
            else
            {
                Debug.LogError("檔案缺失");
                FileLose = true;
            }
        }

        // 將 void 改為 List<string>，這樣別的地方才能「呼叫並拿到」結果
        public List<string> ProcessMatrix(string rawData)
        {

            resultGroups.Clear();
            string[] lines = rawData.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string[][] matrix = new string[lines.Length][];

            for (int i = 0; i < lines.Length; i++)
            {
                matrix[i] = lines[i].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            }



            for (int col = 0; col < 4; col++)
            {
                List<string> columnValues = new List<string>();
                for (int row = 0; row < 3; row++)
                {
                    if (row < matrix.Length && col < matrix[row].Length)
                    {
                        columnValues.Add(matrix[row][col]);
                    }
                }

                string joinedValue = string.Join(",", columnValues);
                resultGroups.Add(joinedValue);

                // 修正處：這裡要印出 joinedValue，而不是整個 resultGroups 列表
                //Debug.Log($"第 {col + 1} 組處理完成: {joinedValue}");
            }

            // 輸出最終結果確認
            for (int i = 0; i < resultGroups.Count; i++)
            {
                // Console.WriteLine 通常用於一般 C#，Unity 建議統一用 Debug.Log
                //Debug.Log($"切割第 {i + 1} 組: {resultGroups[i]}");
            }

            //Debug.Log($"C值:\n{resultGroups[3]}");
            return resultGroups; // 回傳清單
        }

        public string[] StringToVector3(string groupValue)//取得座標
        {
            // 1. 拆分字串
            string[] parts = groupValue.Split(',');

            // 2. 檢查格式是否正確 (必須有三個數值)
            if (parts.Length == 3)
            {
                try
                {
                    // 3. 逐一轉換為 float
                    string list_1 = parts[0].ToString();
                    string list_2 = parts[1].ToString();
                    string list_3 = parts[2].ToString();

                    //Debug.Log($"C值拆分:\n{new Vector3(x, y, z)}");

                    string[] Posa = { list_1, list_2, list_3 };

                    Debug.Log($"Posa{list_1},{list_2},{list_3}");

                    return Posa;
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"數值解析失敗: {e.Message}");
                }
            }

            Debug.LogWarning($"字串格式不正確，無法轉為 Vector3: {groupValue}");
            return null; // 失敗時回傳原點
        }

        public void RecordPoint(Vector3 rawWristPos)//4點取值
        {
            if (virtualAnchors == null || virtualAnchors.Length < 4)
            {
                Debug.LogError("[HandCalibrator] 需要設定 4 個 Virtual Anchors 才能進行 4 點校正!");
                return;
            }

            if (currentStep >= 4)
            {
                Debug.Log("[HandCalibrator] Calibration already done (4 points recorded). Clear to restart.");
                return;
            }

            // Validation: Ensure point is not Zero (Tracking Loss)
            if (rawWristPos.sqrMagnitude < 0.001f)
            {
                Debug.LogWarning("[HandCalibrator] Point is (0,0,0)! Tracking might be lost. Ignored.");
                return;
            }

            // Validation: Ensure point is distinct
            if (currentStep > 0)
            {
                foreach (var p in recordedTrackerPoints)
                {
                    if (Vector3.Distance(rawWristPos, p) < 0.02f) // 5cm
                    {
                        Debug.LogWarning($"[HandCalibrator] Point too close to previous points! Distance: {Vector3.Distance(rawWristPos, p):F4}");
                        return; // Ignore this press
                    }
                }
            }

            recordedTrackerPoints.Add(rawWristPos);//4點
            currentStep++;

            Debug.Log($"[HandCalibrator] Recorded Point {currentStep - 1}: {rawWristPos}");

            if (currentStep == 4)
            {
                ComputeCalibrationMatrix();
            }
        }
        private void ComputeCalibrationMatrix()
        {
            int tempColor = 0;
            bool tempFixed = false;


            //GoToDLLRightPoint.Clear();



            ////GoToDLLRightPoint = recordedTrackerPoints;
            //GoToDLLRightPoint = new List<Vector3>(recordedTrackerPoints);

            //for (int i = 0; i < GoToDLLRightPoint.Count; i++)
            //{
            //    OrionWrapper.Instance.CaptureRealsense(GoToDLLRightPoint[i], i);
            //}



            //OrionWrapper.Instance.DoZCalibration(true, true, out tempColor, out tempFixed);


            if (handID == 0)
            {
                GoToDLLRightPoint.Clear();



                //GoToDLLRightPoint = recordedTrackerPoints;
                GoToDLLRightPoint = new List<Vector3>(recordedTrackerPoints);

                for (int i = 0; i < GoToDLLRightPoint.Count; i++)
                {
                    OrionWrapper.Instance.CaptureRealsense(GoToDLLRightPoint[i], i);
                }



                OrionWrapper.Instance.DoZCalibration(true, true, out tempColor, out tempFixed);
                Debug.Log($"完成右手4點校正:\n{GoToDLLRightPoint[0]}\n{GoToDLLRightPoint[1]}\n{GoToDLLRightPoint[2]}\n{GoToDLLRightPoint[3]}");

            }
            if (handID == 1)
            {
                GoToDLLLeftPoint.Clear();


                GoToDLLLeftPoint = new List<Vector3>(recordedTrackerPoints);
                for (int i = 0; i < GoToDLLLeftPoint.Count; i++)
                {
                    OrionWrapper.Instance.CaptureRealsense(GoToDLLLeftPoint[i], i);
                }


                OrionWrapper.Instance.DoZCalibration(true, false, out tempColor, out tempFixed);
                Debug.Log($"完成左手4點校正:\n{GoToDLLLeftPoint[0]}\n{GoToDLLLeftPoint[1]}\n{GoToDLLLeftPoint[2]}\n{GoToDLLLeftPoint[3]}");

            }

            /*switch (handID)
            {
                case 0:
                    GoToDLLRightPoint.Clear();



                    //GoToDLLRightPoint = recordedTrackerPoints;
                    GoToDLLRightPoint = new List<Vector3>(recordedTrackerPoints);

                    for (int i = 0; i < GoToDLLRightPoint.Count; i++)
                    {
                        OrionWrapper.Instance.CaptureRealsense(GoToDLLRightPoint[i], i);
                    }



                    OrionWrapper.Instance.DoZCalibration(true, true, out tempColor, out tempFixed);


                    //Clear();
                    //Debug.Log($"完成右手4點校正:\n{GoToDLLRightPoint[0]}\n{GoToDLLRightPoint[1]}\n{GoToDLLRightPoint[2]}\n{GoToDLLRightPoint[3]}");
                    break;
                case 1:
                    GoToDLLLeftPoint.Clear();


                    GoToDLLLeftPoint = recordedTrackerPoints;
                    for (int i = 0; i < GoToDLLLeftPoint.Count; i++)
                    {
                        OrionWrapper.Instance.CaptureRealsense(GoToDLLLeftPoint[i], i);
                    }


                    OrionWrapper.Instance.DoZCalibration(true, false, out tempColor, out tempFixed);

                    //Clear();
                    //Debug.Log($"完成左手4點校正:\n{GoToDLLLeftPoint[0]}\n{GoToDLLLeftPoint[1]}\n{GoToDLLLeftPoint[2]}\n{GoToDLLLeftPoint[3]}");
                    break;
            }*/

            IsCalibrated = true;
            HandBoneRetargeting.autoAlignToWrist = false;
            GetRegFile();

        }
        /*private void ComputeCalibrationMatrix()
        {
            // ---------------------------------------------------------
            // 4 點基準平均法 (Basis Averaging)
            // 利用第 4 點來平均 X 軸與 Z 軸向量，減少手抖誤差
            // ---------------------------------------------------------

            // 1. Tracker Points (按照使用者的 ㄈ字型順序: 左上 -> 右上 -> 右下 -> 左下)
            // 將物理紀錄點映射回矩陣計算用的定義 (t0=左下, t1=右下, t2=左上, t3=右上)
            Vector3 t2 = recordedTrackerPoints[0]; // 使用者採樣點0 = 左上
            Vector3 t3 = recordedTrackerPoints[1]; // 使用者採樣點1 = 右上
            Vector3 t1 = recordedTrackerPoints[2]; // 使用者採樣點2 = 右下
            Vector3 t0 = recordedTrackerPoints[3]; // 使用者採樣點3 = 左下

            // Origin
            Vector3 t_origin = t0;
            // Average X-Axis: (P1-P0) + (P3-P2)
            Vector3 t_x = ((t1 - t0).normalized + (t3 - t2).normalized).normalized;
            // Average Z-Axis: (P2-P0) + (P3-P1)
            Vector3 t_z_rough = ((t2 - t0).normalized + (t3 - t1).normalized).normalized;
            // Orthogonalize Y
            Vector3 t_y = Vector3.Cross(t_z_rough, t_x).normalized; // Y is Up
            // Recalculate Orthogonal Z
            Vector3 t_z = Vector3.Cross(t_x, t_y).normalized;

            // Tracker Orientation -> World Orientation
            Quaternion rot_t = Quaternion.LookRotation(t_z, t_y);
            Matrix4x4 mat_t = Matrix4x4.TRS(t_origin, rot_t, Vector3.one);

            // 2. Virtual Points (From Anchors)
            Vector3 v0 = virtualAnchors[0].position;
            Vector3 v1 = virtualAnchors[1].position;
            Vector3 v2 = virtualAnchors[2].position;
            Vector3 v3 = virtualAnchors[3].position;

            Vector3 v_origin = v0;
            Vector3 v_x = ((v1 - v0).normalized + (v3 - v2).normalized).normalized;
            Vector3 v_z_rough = ((v2 - v0).normalized + (v3 - v1).normalized).normalized;
            Vector3 v_y = Vector3.Cross(v_z_rough, v_x).normalized;
            Vector3 v_z = Vector3.Cross(v_x, v_y).normalized;

            Quaternion rot_v = Quaternion.LookRotation(v_z, v_y);
            // Matrix4x4 mat_v = Matrix4x4.TRS(v_origin, rot_v, Vector3.one); // Removed duplicate

            // 3. Scale Calculation (Auto vs Manual)
            float scaleFactor = 1.0f;
            if (autoScale)
            {
                float t_dist = Vector3.Distance(t0, t1); // Real Distance (Meters)
                float v_dist = Vector3.Distance(v0, v1); // Virtual Distance (Unity Units)

                if (t_dist > 0.01f)
                {
                    scaleFactor = v_dist / t_dist;
                    Debug.Log($"[HandCalibrator] Auto-Scale Calculated: {scaleFactor:F2} (Virtual:{v_dist:F2} / Real:{t_dist:F2})");
                }
                else
                {
                    Debug.LogWarning("[HandCalibrator] Real distance too small for auto-scale! Defaulting to 1.");
                }
            }
            else
            {
                scaleFactor = manualScale;
            }

            calculatedScale = scaleFactor; // Update Debug Field

            // Apply Scale to the Virtual Matrix
            // We scale the virtual space relative to the tracker space
            Matrix4x4 mat_v = Matrix4x4.TRS(v_origin, rot_v, Vector3.one * scaleFactor);

            // 4. Compute Transform M
            // M * T = V  =>  M = V * Inverse(T)
            // Note: mat_t has scale 1, so inverse is safe
            calibrationMatrix = mat_v * mat_t.inverse;

            IsCalibrated = true;
            Debug.Log($"[HandCalibrator] 4-Point Calibration Complete! Matrix:\n{calibrationMatrix}");
        }*/

        public void Clear()
        {
            //IsCalibrated = false;
            //currentStep = 0;
            //recordedTrackerPoints.Clear();
            //calibrationMatrix = Matrix4x4.identity;
            IsCalibrated = false;
            currentStep = 0;
            recordedTrackerPoints.Clear();
            GoToDLLRightPoint.Clear();
            GoToDLLLeftPoint.Clear();
            calibrationMatrix = Matrix4x4.identity;
        }

        private void Update()
        {

            if (Input.GetKeyDown(calibrationKey))
            {
                FileLose = true;

                HandBoneRetargeting.autoAlignToWrist = true;

                if (IsCalibrated)
                {
                    Debug.Log("[HandCalibrator] Clearing previous calibration...");
                    Clear();
                }
                else
                {
                    // Only record if we have valid data (checked via _isTracking)
                    if (_isTracking)
                    {
                        //RecordPoint(_lastRawWristPos);//2026/03/02
                        StartCoroutine(RecordPointRoutine());
                    }
                    else
                    {
                        Debug.LogWarning("[HandCalibrator] Cannot record point: No hand tracked!");
                    }
                }
            }
        }


        public void UpdateAlignmentMatrix()
        {
            if (posforrealsense == null || vpospara == null) return;

            // 計算從 pospara 到 virtualTarget 的變換矩陣
            // 這裡我們取 virtualTarget 的 TRS 乘以 pospara 的 Inverse
            alignmentMatrix = vpospara.localToWorldMatrix * posforrealsense.worldToLocalMatrix;

            Debug.Log("[HandCalibrator] Alignment Matrix Updated!");
        }

        private IEnumerator RecordPointRoutine()
        {
            Debug.Log($"[HandCalibrator] 正在採樣第 {currentStep} 點，請保持手部穩定...");
            Vector3 sum = Vector3.zero;
            int frames = 10;

            for (int i = 0; i < frames; i++)
            {
                // 建議直接用 data.wrist_position 避免被 pospara 的父物件座標污染
                sum += pospara.position;
                yield return null;
            }

            Vector3 averagedPos = sum / (float)frames;

            // 原本 RecordPoint 的邏輯
            RecordPoint(averagedPos);
        }

        private void OnGUI()
        {
            if (!showGUI) return;

            // Offset GUI based on Hand ID to avoid overlap
            float xOffset = (handID == 0) ? 10 : 320;
            // Background color hint: Right=Green, Left=Yellow
            Color titleColor = (handID == 0) ? Color.green : Color.yellow;

            GUILayout.BeginArea(new Rect(xOffset, 10 + (GetHashCode() % 100), 300, 250), GUI.skin.box);

            GUI.color = titleColor;
            GUILayout.Label($"<b>{(handID == 0 ? "RIGHT" : "LEFT")} Hand Calibrator</b>");
            GUI.color = Color.white;

            if (!_isTracking)
            {
                GUI.color = Color.red;
                GUILayout.Label("Status: NO HAND DETECTED");
                GUI.color = Color.white;
                GUILayout.Label("(Please put your hand in view)");
                GUILayout.EndArea();
                return;
            }

            if (IsCalibrated)
            {
                GUI.color = Color.green;
                GUILayout.Label("Status: CALIBRATED");
                GUI.color = Color.white;
                GUILayout.Label($"Press '{calibrationKey}' to Reset");
                // Debug Matrix
                // GUILayout.Label($"Matrix Pos: {calibrationMatrix.GetColumn(3)}");
            }
            else
            {
                GUI.color = Color.cyan;
                GUILayout.Label($"Status: Recording Step {currentStep}/4");
                GUI.color = Color.white;

                // 顯示ㄈ字型順序引導
                string[] stepNames = { "Top-Left (左上)", "Top-Right (右上)", "Bottom-Right (右下)", "Bottom-Left (左下)" };
                string currentInstruction = (currentStep < 4) ? stepNames[currentStep] : "Done";

                GUILayout.Label($"Action: Move & Press '{calibrationKey}'");
                GUILayout.Label($"Target: <b>{currentInstruction}</b>");
            }

            GUILayout.Space(5);
            GUILayout.Label($"Raw Wrist: {_lastRawWristPos}");
            if (IsCalibrated)
            {
                // Calculate preview
                Vector3 preview = _lastRawWristPos;
                preview = calibrationMatrix.MultiplyPoint3x4(preview);
                GUILayout.Label($"Calib Wrist: {preview}");
                GUILayout.Label($"Calib Wrist: {preview}");
                GUILayout.Label($"Scale: {calculatedScale:F2}x");

                // [Feature] Runtime Scale Control
                GUILayout.BeginHorizontal();
                autoScale = GUILayout.Toggle(autoScale, "Auto Scale");
                if (!autoScale)
                {
                    GUILayout.Label($"Man: {manualScale}");
                    if (GUILayout.Button("1000x")) manualScale = 1000f;
                }
                GUILayout.EndHorizontal();
            }

            // Validation Warning
            if (virtualAnchors == null || virtualAnchors.Length < 4)
            {
                GUI.color = Color.red;
                GUILayout.Label("WARNING: Virtual Anchors Missing!");
            }
            else
            {
                if (virtualAnchors[0] == null) GUILayout.Label("Error: Anchor 0 is null");
            }

            GUILayout.EndArea();
        }

        public void ApplyToHandData(ref HandData data)
        {

            // Only process data for OUR hand ID
            if (data.id != handID) return;

            // Update tracking status for GUI
            _isTracking = data.is_tracked;

            if (!data.is_tracked) return;

            // 0. Capture Raw Position (For Recording & Debug)
            // Note: HTON_Vector3 -> Unity Vector3


            _lastRawWristPos = new Vector3(pospara.position.x, pospara.position.y, pospara.position.z);//手腕點
            //_lastRawWristPos = new Vector3(data.wrist_position.x, data.wrist_position.y, data.wrist_position.z);//手腕點


            //if (IsCalibrated) return;

            // Debug Log every 300 frames (approx 5 sec)
            if (Time.frameCount % 300 == 0 && handID == 0) // Log only for right hand to avoid spam
            {
                // Debug.Log($"[HandCalibrator] ApplyToHandData (ID:{data.id}) - Raw: {_lastRawWristPos} -> Calibrated: {calibrationMatrix.MultiplyPoint3x4(_lastRawWristPos)}");
            }

            // 1. Wrist
            //ApplyToVector(ref data.wrist_position);

            if (data.bone_rotations != null)
            {
                for (int i = 0; i < data.bone_rotations.Length; i++)
                    ApplyToQuaternion(ref data.bone_rotations[i]);
            }

            if (data.joint_positions != null)
            {
                for (int i = 0; i < data.joint_positions.Length; i++)
                    ApplyToVector(ref data.joint_positions[i]);
            }

            if (data.tip_positions != null)
            {
                for (int i = 0; i < data.tip_positions.Length; i++)
                    ApplyToVector(ref data.tip_positions[i]);
            }


            //***移動座標***
            //// 假設你要把整隻手往 X軸 推 50，往 Y軸 抬高 100
            //// (1) 位移主手腕
            if (!FileLose && DLLI != null && DLLJ != null && DLLK != null && DLLC != null)
            {
                HandBoneRetargeting.autoAlignToWrist = false;
                Vector3 relativeInput = pospara.position - posforrealsense.position;

                // 2. 套入 DLL 矩陣運算 (原本的公式，但輸入換成相對值)
                // 注意：如果你的 .reg 檔包含平移，DLLC 可能要視情況調整


                float Mx, My, Mz;

                Mx = float.Parse(DLLI[0]) * relativeInput.x + float.Parse(DLLI[1]) * relativeInput.y + float.Parse(DLLI[2]) * relativeInput.z + float.Parse(DLLC[0]);
                My = float.Parse(DLLJ[0]) * relativeInput.x + float.Parse(DLLJ[1]) * relativeInput.y + float.Parse(DLLJ[2]) * relativeInput.z + float.Parse(DLLC[1]);
                Mz = float.Parse(DLLK[0]) * relativeInput.x + float.Parse(DLLK[1]) * relativeInput.y + float.Parse(DLLK[2]) * relativeInput.z + float.Parse(DLLC[2]);
                //Mx = float.Parse(DLLI[0]) * pospara.position.x + float.Parse(DLLI[1]) * pospara.position.y + float.Parse(DLLI[2]) * pospara.position.z + float.Parse(DLLC[0]);
                //My = float.Parse(DLLJ[0]) * pospara.position.x + float.Parse(DLLJ[1]) * pospara.position.y + float.Parse(DLLJ[2]) * pospara.position.z + float.Parse(DLLC[1]);
                //Mz = float.Parse(DLLK[0]) * pospara.position.x + float.Parse(DLLK[1]) * pospara.position.y + float.Parse(DLLK[2]) * pospara.position.z + float.Parse(DLLC[2]);
                //Mx = float.Parse(DLLI[0]) * data.wrist_position.x + float.Parse(DLLI[1]) * data.wrist_position.y + float.Parse(DLLI[2]) * data.wrist_position.z + float.Parse(DLLC[0]);
                //My = float.Parse(DLLJ[0]) * data.wrist_position.x + float.Parse(DLLJ[1]) * data.wrist_position.y + float.Parse(DLLJ[2]) * data.wrist_position.z + float.Parse(DLLC[1]);
                //Mz = float.Parse(DLLK[0]) * data.wrist_position.x + float.Parse(DLLK[1]) * data.wrist_position.y + float.Parse(DLLK[2]) * data.wrist_position.z + float.Parse(DLLC[2]);
                
                //Wrist.position = new Vector3(-Mx, Mz, My);



                Vector3 calibratedPos = new Vector3(-Mx, Mz, My);

                // 2. [核心修改]：乘上疊合矩陣進行最後的重合
                Vector3 finalWorldPos = alignmentMatrix.MultiplyPoint3x4(calibratedPos);

                // 3. 更新 Wrist 位置
                Wrist.position = finalWorldPos;



                //Debug.LogWarning($"Wrist{(Mx, My, Mz)}");
                // (2) 位移 21 顆關節球 
                //if (data.joint_positions != null)
                //{
                //    for (int i = 0; i < data.joint_positions.Length; i++)
                //    {
                //        data.joint_positions[i].x = -1 * float.Parse(DLLI[0]) * data.joint_positions[i].x + float.Parse(DLLJ[0]) * data.joint_positions[i].y + float.Parse(DLLK[0]) * data.joint_positions[i].z + float.Parse(DLLC[0]);
                //        data.joint_positions[i].y = -1 * float.Parse(DLLI[1]) * data.joint_positions[i].x + float.Parse(DLLJ[1]) * data.joint_positions[i].y + float.Parse(DLLK[1]) * data.joint_positions[i].z + float.Parse(DLLC[1]);
                //        data.joint_positions[i].z = float.Parse(DLLI[2]) * data.joint_positions[i].x + float.Parse(DLLJ[2]) * data.joint_positions[i].y + float.Parse(DLLK[2]) * data.joint_positions[i].z + float.Parse(DLLC[2]);
                //    }
                //}
                //// (3) 位移 5 個指尖端點
                //if (data.tip_positions != null)
                //{
                //    for (int i = 0; i < data.tip_positions.Length; i++)
                //    {
                //        data.tip_positions[i].x = -1 * float.Parse(DLLI[0]) * data.tip_positions[i].x + float.Parse(DLLJ[0]) * data.tip_positions[i].y + float.Parse(DLLK[0]) * data.tip_positions[i].z + float.Parse(DLLC[0]);
                //        data.tip_positions[i].y = -1 * float.Parse(DLLI[1]) * data.tip_positions[i].x + float.Parse(DLLJ[1]) * data.tip_positions[i].y + float.Parse(DLLK[1]) * data.tip_positions[i].z + float.Parse(DLLC[1]);
                //        data.tip_positions[i].z = float.Parse(DLLI[2]) * data.tip_positions[i].x + float.Parse(DLLJ[2]) * data.tip_positions[i].y + float.Parse(DLLK[2]) * data.tip_positions[i].z + float.Parse(DLLC[2]);
                //    }
                //}



                //ZDrillC.x = Z_Para.Para[0] * FDrillC.x + Z_Para.Para[1] * FDrillC.y + Z_Para.Para[2] * FDrillC.z + Z_Para.Para[3];
                //ZDrillC.y = Z_Para.Para[4] * FDrillC.x + Z_Para.Para[5] * FDrillC.y + Z_Para.Para[6] * FDrillC.z + Z_Para.Para[7];
                //ZDrillC.z = Z_Para.Para[8] * FDrillC.x + Z_Para.Para[9] * FDrillC.y + Z_Para.Para[10] * FDrillC.z + Z_Para.Para[11];
            }

        }

        private void ApplyToVector(ref HTON_Vector3 vStruct)
        {
            Vector3 v = new Vector3(vStruct.x, vStruct.y, vStruct.z);
            v = calibrationMatrix.MultiplyPoint3x4(v);
            vStruct.x = v.x; vStruct.y = v.y; vStruct.z = v.z;
        }

        private void ApplyToQuaternion(ref HTON_Quaternion qStruct)
        {
            Quaternion q = new Quaternion(qStruct.x, qStruct.y, qStruct.z, qStruct.w);
            q = calibrationMatrix.rotation * q;
            qStruct.x = q.x; qStruct.y = q.y; qStruct.z = q.z; qStruct.w = q.w;
        }
    }
}





