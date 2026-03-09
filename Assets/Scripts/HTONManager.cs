//using System;
//using System.Runtime.InteropServices;
//using System.Text;
//using UnityEngine;
//using UnityEngine.UI;
//namespace HTON.Core
//{
//    // --- 1. 資料結構 ---
//    [StructLayout(LayoutKind.Sequential, Pack = 1)]
//    public struct HTON_Vector3
//    {
//        public float x, y, z;
//        public Vector3 ToUnity() => new Vector3(x, y, z);
//    }
//    [StructLayout(LayoutKind.Sequential, Pack = 1)]
//    public struct HTON_Quaternion
//    {
//        public float x, y, z, w;
//        public Quaternion ToUnity() => new Quaternion(x, y, z, w);
//    }
//    [StructLayout(LayoutKind.Sequential, Pack = 1)]
//    public struct HandData
//    {
//        public int id; // 0: Right Slot (Green), 1: Left Slot (Yellow)
//        [MarshalAs(UnmanagedType.I1)] public bool is_tracked;
//        public float confidence;
//        public HTON_Vector3 wrist_position;
//        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 21)] public HTON_Quaternion[] bone_rotations;
//        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)] public HTON_Vector3[] tip_positions;
//        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 21)] public HTON_Vector3[] joint_positions;
//        public static HandData Create()
//        {
//            return new HandData
//            {
//                bone_rotations = new HTON_Quaternion[21],
//                tip_positions = new HTON_Vector3[5],
//                joint_positions = new HTON_Vector3[21]
//            };
//        }
//    }
//    // --- 2. 濾波器 ---
//    public class OneEuroFilter
//    {
//        public float mincutoff, beta, dcutoff;
//        private Vector3 lastValue, lastDeriv;
//        private float lastTime;
//        private bool firstTime = true;
//        public OneEuroFilter(float mc = 1.0f, float b = 0.01f, float dc = 1.0f)
//        {
//            mincutoff = mc; beta = b; dcutoff = dc;
//            lastTime = -1;
//        }
//        private float Alpha(float cutoff, float dt)
//        {
//            float tau = 1.0f / (2 * Mathf.PI * cutoff);
//            return 1.0f / (1.0f + tau / dt);
//        }
//        public Vector3 Filter(Vector3 value)
//        {
//            float now = Time.time;
//            if (firstTime)
//            {
//                firstTime = false; lastValue = value; lastTime = now;
//                return value;
//            }
//            float dt = now - lastTime;
//            if (dt <= 0) dt = 0.016f;
//            Vector3 deriv = (value - lastValue) / dt;
//            lastDeriv = Vector3.Lerp(lastDeriv, deriv, Alpha(dcutoff, dt));
//            float cutoff = mincutoff + beta * lastDeriv.magnitude;
//            Vector3 result = Vector3.Lerp(lastValue, value, Alpha(cutoff, dt));
//            lastValue = result; lastTime = now;
//            return result;
//        }
//        public void Reset() { firstTime = true; }
//    }
//    // --- 3. 管理器 ---
//    public class HTONManager : MonoBehaviour
//    {
//        private const string DLL_NAME = "HTON_Core";
//        [DllImport(DLL_NAME)] private static extern bool HTON_Initialize([MarshalAs(UnmanagedType.LPStr)] string serial);
//        [DllImport(DLL_NAME)] private static extern int HTON_Update([In, Out] HandData[] outHands, int maxHands);
//        [DllImport(DLL_NAME)] private static extern bool HTON_GetVideoFrame(IntPtr outBuf, int w, int h);
//        [DllImport(DLL_NAME)] private static extern void HTON_GetStatus(StringBuilder buffer, int length);
//        [DllImport(DLL_NAME)] private static extern void HTON_Shutdown();
//        [Header("Camera Settings")]
//        public string deviceSerial = "";
//        public bool showVideoPreview = true;

//        [Header("Smoothing (OneEuro)")]
//        [Range(0.1f, 10f)] public float minCutoff = 1.0f;
//        [Range(0.001f, 0.1f)] public float betaValue = 0.01f;
//        [Header("Hand Data (Slots)")]
//        [Tooltip("Slot 0: Right Hand / Marker Priority (Green spheres)")]
//        public HandData rightHandData;
//        [Tooltip("Slot 1: Left Hand (Yellow spheres)")]
//        public HandData leftHandData;
//        [Header("UI Feedback")]
//        public RawImage videoDisplay;
//        public Text statusDisplay; // 顯示 Marker: YES/NO
//        private HandData[] m_updateBuffer = new HandData[2];
//        private bool m_isInitialized = false;
//        private GameObject[][] m_debugSpheres;
//        private OneEuroFilter[][] m_filters;
//        private Texture2D m_videoTexture;
//        private IntPtr m_videoBufferPtr;
//        private const int FRAME_WIDTH = 640;
//        private const int FRAME_HEIGHT = 480;
//        private StringBuilder m_statusBuilder = new StringBuilder(256);
//        void Awake()
//        {
//            rightHandData = HandData.Create();
//            leftHandData = HandData.Create();
//            m_updateBuffer[0] = rightHandData;
//            m_updateBuffer[1] = leftHandData;
//            m_debugSpheres = new GameObject[2][];
//            m_filters = new OneEuroFilter[2][];
//            for (int i = 0; i < 2; i++)
//            {
//                m_debugSpheres[i] = new GameObject[21];
//                m_filters[i] = new OneEuroFilter[21];
//                for (int j = 0; j < 21; j++)
//                {
//                    var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
//                    sphere.name = (i == 0) ? $"Right_J{j}" : $"Left_J{j}";
//                    sphere.transform.localScale = Vector3.one * 0.015f;
//                    if (sphere.TryGetComponent<SphereCollider>(out var c)) Destroy(c);
//                    sphere.SetActive(false);
//                    m_debugSpheres[i][j] = sphere;
//                    sphere.GetComponent<Renderer>().material.color = (i == 0) ? Color.green : Color.yellow;
//                    m_filters[i][j] = new OneEuroFilter();
//                }
//            }
//            if (showVideoPreview)
//            {
//                m_videoTexture = new Texture2D(FRAME_WIDTH, FRAME_HEIGHT, TextureFormat.RGB24, false);
//                m_videoBufferPtr = Marshal.AllocHGlobal(FRAME_WIDTH * FRAME_HEIGHT * 3);
//            }
//        }
//        void Start()
//        {
//            try
//            {
//                m_isInitialized = HTON_Initialize(deviceSerial);
//                if (m_isInitialized && videoDisplay != null) videoDisplay.texture = m_videoTexture;
//            }
//            catch (Exception e)
//            {
//                Debug.LogError("[HTON] Start Error: " + e.Message);
//            }
//        }
//        void Update()
//        {
//            if (!m_isInitialized) return;
//            // 從 DLL 獲取數據
//            HTON_Update(m_updateBuffer, 2);

//            // 同步回 Inspector 顯示
//            rightHandData = m_updateBuffer[0];
//            leftHandData = m_updateBuffer[1];
//            // 更新球體
//            for (int i = 0; i < 2; i++)
//            {
//                bool show = m_updateBuffer[i].is_tracked;
//                for (int j = 0; j < 21; j++)
//                {
//                    m_debugSpheres[i][j].SetActive(show);
//                    if (show)
//                    {
//                        m_filters[i][j].mincutoff = minCutoff;
//                        m_filters[i][j].beta = betaValue;
//                        m_debugSpheres[i][j].transform.position = m_filters[i][j].Filter(m_updateBuffer[i].joint_positions[j].ToUnity());
//                    }
//                    else
//                    {
//                        m_filters[i][j].Reset();
//                    }
//                }
//            }
//            // 更新預覽圖
//            if (showVideoPreview && m_videoTexture != null && videoDisplay != null)
//            {
//                if (HTON_GetVideoFrame(m_videoBufferPtr, FRAME_WIDTH, FRAME_HEIGHT))
//                {
//                    m_videoTexture.LoadRawTextureData(m_videoBufferPtr, FRAME_WIDTH * FRAME_HEIGHT * 3);
//                    m_videoTexture.Apply();
//                }
//            }
//            // 更新狀態看板 (Marker 偵測狀況)
//            if (statusDisplay != null && Time.frameCount % 5 == 0)
//            {
//                HTON_GetStatus(m_statusBuilder, m_statusBuilder.Capacity);
//                statusDisplay.text = m_statusBuilder.ToString();
//            }
//        }
//        void OnApplicationQuit()
//        {
//            if (m_isInitialized) HTON_Shutdown();
//            if (m_videoBufferPtr != IntPtr.Zero) Marshal.FreeHGlobal(m_videoBufferPtr);
//        }
//    }
//}




//using System;
//using System.Runtime.InteropServices;
//using System.Text;
//using UnityEngine;
//using UnityEngine.UI;

//namespace HTON.Core
//{
//    // --- 1. 資料結構 ---
//    [StructLayout(LayoutKind.Sequential, Pack = 1)]
//    public struct HTON_Vector3
//    {
//        public float x, y, z;
//        public Vector3 ToUnity() => new Vector3(x, y, z);
//    }

//    [StructLayout(LayoutKind.Sequential, Pack = 1)]
//    public struct HTON_Quaternion
//    {
//        public float x, y, z, w;
//        public Quaternion ToUnity() => new Quaternion(x, y, z, w);
//    }

//    [StructLayout(LayoutKind.Sequential, Pack = 1)]
//    public struct HandData
//    {
//        public int id; // 0: Right Slot (Green), 1: Left Slot (Yellow)
//        [MarshalAs(UnmanagedType.I1)] public bool is_tracked;
//        public float confidence;
//        public HTON_Vector3 wrist_position;
//        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 21)] public HTON_Quaternion[] bone_rotations;
//        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)] public HTON_Vector3[] tip_positions;
//        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 21)] public HTON_Vector3[] joint_positions;

//        // --- 修正處: 必須補上這兩個欄位以匹配 C++ DLL ---
//        public HTON_Vector3 marker_position;
//        public uint has_marker_flag;

//        public static HandData Create()
//        {
//            return new HandData
//            {
//                bone_rotations = new HTON_Quaternion[21],
//                tip_positions = new HTON_Vector3[5],
//                joint_positions = new HTON_Vector3[21]
//            };
//        }
//    }

//    // --- 2. 濾波器 ---
//    public class OneEuroFilter
//    {
//        public float mincutoff, beta, dcutoff;
//        private Vector3 lastValue, lastDeriv;
//        private float lastTime;
//        private bool firstTime = true;

//        public OneEuroFilter(float mc = 1.0f, float b = 0.01f, float dc = 1.0f)
//        {
//            mincutoff = mc; beta = b; dcutoff = dc;
//            lastTime = -1;
//        }

//        private float Alpha(float cutoff, float dt)
//        {
//            float tau = 1.0f / (2 * Mathf.PI * cutoff);
//            return 1.0f / (1.0f + tau / dt);
//        }

//        public Vector3 Filter(Vector3 value)
//        {
//            float now = Time.time;
//            if (firstTime)
//            {
//                firstTime = false; lastValue = value; lastTime = now;
//                return value;
//            }
//            float dt = now - lastTime;
//            if (dt <= 0) dt = 0.016f;

//            Vector3 deriv = (value - lastValue) / dt;
//            lastDeriv = Vector3.Lerp(lastDeriv, deriv, Alpha(dcutoff, dt));
//            float cutoff = mincutoff + beta * lastDeriv.magnitude;
//            Vector3 result = Vector3.Lerp(lastValue, value, Alpha(cutoff, dt));
//            lastValue = result; lastTime = now;
//            return result;
//        }

//        public void Reset() { firstTime = true; }
//    }

//    // --- 3. 管理器 ---
//    public class HTONManager : MonoBehaviour
//    {
//        private const string DLL_NAME = "HTON_Core";

//        [DllImport(DLL_NAME)] private static extern bool HTON_Initialize([MarshalAs(UnmanagedType.LPStr)] string serial);
//        [DllImport(DLL_NAME)] private static extern int HTON_Update([In, Out] HandData[] outHands, int maxHands);
//        [DllImport(DLL_NAME)] private static extern bool HTON_GetVideoFrame(IntPtr outBuf, int w, int h);
//        [DllImport(DLL_NAME)] private static extern void HTON_GetStatus(StringBuilder buffer, int length);
//        [DllImport(DLL_NAME)] private static extern void HTON_Shutdown();

//        [Header("Camera Settings")]
//        public string deviceSerial = "";
//        public bool showVideoPreview = true;

//        [Header("Smoothing (OneEuro)")]
//        [Range(0.1f, 10f)] public float minCutoff = 1.0f;
//        [Range(0.001f, 0.1f)] public float betaValue = 0.01f;

//        [Header("Hand Data (Slots)")]
//        [Tooltip("Slot 0: Right Hand / Marker Priority (Green spheres)")]
//        public HandData rightHandData;
//        [Tooltip("Slot 1: Left Hand (Yellow spheres)")]
//        public HandData leftHandData;

//        [Header("UI Feedback")]
//        public RawImage videoDisplay;
//        public Text statusDisplay; // 顯示 Marker: YES/NO

//        private HandData[] m_updateBuffer = new HandData[2];
//        private bool m_isInitialized = false;
//        private GameObject[][] m_debugSpheres;
//        private OneEuroFilter[][] m_filters;
//        private Texture2D m_videoTexture;
//        private IntPtr m_videoBufferPtr;
//        private const int FRAME_WIDTH = 640;
//        private const int FRAME_HEIGHT = 480;
//        private StringBuilder m_statusBuilder = new StringBuilder(256);

//        void Awake()
//        {
//            rightHandData = HandData.Create();
//            leftHandData = HandData.Create();
//            m_updateBuffer[0] = rightHandData;
//            m_updateBuffer[1] = leftHandData;

//            m_debugSpheres = new GameObject[2][];
//            m_filters = new OneEuroFilter[2][];

//            for (int i = 0; i < 2; i++)
//            {
//                m_debugSpheres[i] = new GameObject[21];
//                m_filters[i] = new OneEuroFilter[21];

//                for (int j = 0; j < 21; j++)
//                {
//                    var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
//                    sphere.name = (i == 0) ? $"Right_J{j}" : $"Left_J{j}";
//                    sphere.transform.localScale = Vector3.one * 0.015f;
//                    if (sphere.TryGetComponent<SphereCollider>(out var c)) Destroy(c);
//                    sphere.SetActive(false);
//                    m_debugSpheres[i][j] = sphere;
//                    sphere.GetComponent<Renderer>().material.color = (i == 0) ? Color.green : Color.yellow;
//                    m_filters[i][j] = new OneEuroFilter();
//                }
//            }

//            if (showVideoPreview)
//            {
//                m_videoTexture = new Texture2D(FRAME_WIDTH, FRAME_HEIGHT, TextureFormat.RGB24, false);
//                m_videoBufferPtr = Marshal.AllocHGlobal(FRAME_WIDTH * FRAME_HEIGHT * 3);
//            }
//        }

//        void Start()
//        {
//            try
//            {
//                m_isInitialized = HTON_Initialize(deviceSerial);
//                if (m_isInitialized && videoDisplay != null) videoDisplay.texture = m_videoTexture;
//            }
//            catch (Exception e)
//            {
//                Debug.LogError("[HTON] Start Error: " + e.Message);
//            }
//        }

//        void Update()
//        {
//            if (!m_isInitialized) return;

//            // 從 DLL 獲取數據
//            HTON_Update(m_updateBuffer, 2);

//            // 同步回 Inspector 顯示
//            rightHandData = m_updateBuffer[0];
//            leftHandData = m_updateBuffer[1];

//            // 更新球體
//            for (int i = 0; i < 2; i++)
//            {
//                bool show = m_updateBuffer[i].is_tracked;
//                for (int j = 0; j < 21; j++)
//                {
//                    if (Input.GetKeyDown("c"))
//                    {
//                        m_debugSpheres[i][j].GetComponent<Renderer>().enabled = false;
//                    }
//                    m_debugSpheres[i][j].SetActive(show);
//                    if (show)
//                    {
//                        m_filters[i][j].mincutoff = minCutoff;
//                        m_filters[i][j].beta = betaValue;
//                        m_debugSpheres[i][j].transform.position = m_filters[i][j].Filter(m_updateBuffer[i].joint_positions[j].ToUnity());
//                    }
//                    else
//                    {
//                        m_filters[i][j].Reset();
//                    }
//                }
//            }

//            // 更新預覽圖
//            if (showVideoPreview && m_videoTexture != null && videoDisplay != null)
//            {
//                if (HTON_GetVideoFrame(m_videoBufferPtr, FRAME_WIDTH, FRAME_HEIGHT))
//                {
//                    m_videoTexture.LoadRawTextureData(m_videoBufferPtr, FRAME_WIDTH * FRAME_HEIGHT * 3);
//                    m_videoTexture.Apply();
//                }
//            }

//            // 更新狀態看板 (Marker 偵測狀況)
//            if (statusDisplay != null && Time.frameCount % 5 == 0)
//            {
//                HTON_GetStatus(m_statusBuilder, m_statusBuilder.Capacity);
//                statusDisplay.text = m_statusBuilder.ToString();
//            }
//        }

//        void OnApplicationQuit()
//        {
//            if (m_isInitialized) HTON_Shutdown();
//            if (m_videoBufferPtr != IntPtr.Zero) Marshal.FreeHGlobal(m_videoBufferPtr);
//        }
//    }
//}



using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace HTON.Core
{
    // --- 1. 資料結構 ---
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct HTON_Vector3
    {
        public float x, y, z;
        public Vector3 ToUnity() => new Vector3(x, y, z);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct HTON_Quaternion
    {
        public float x, y, z, w;
        public Quaternion ToUnity() => new Quaternion(x, y, z, w);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct HandData
    {
        public int id; // 0: Right Slot (Green), 1: Left Slot (Yellow)
        [MarshalAs(UnmanagedType.I1)] public bool is_tracked;
        public float confidence;
        public HTON_Vector3 wrist_position;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 21)] public HTON_Quaternion[] bone_rotations;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)] public HTON_Vector3[] tip_positions;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 21)] public HTON_Vector3[] joint_positions;

        // --- 修正處: 必須補上這兩個欄位以匹配 C++ DLL ---
        public HTON_Vector3 marker_position;
        public uint has_marker_flag;

        public static HandData Create()
        {
            return new HandData
            {
                bone_rotations = new HTON_Quaternion[21],
                tip_positions = new HTON_Vector3[5],
                joint_positions = new HTON_Vector3[21]
            };
        }
    }

    // --- 2. 濾波器 ---
    public class OneEuroFilter
    {
        public float mincutoff, beta, dcutoff;
        private Vector3 lastValue, lastDeriv;
        private float lastTime;
        private bool firstTime = true;

        public OneEuroFilter(float mc = 1.0f, float b = 0.01f, float dc = 1.0f)
        {
            mincutoff = mc; beta = b; dcutoff = dc;
            lastTime = -1;
        }

        private float Alpha(float cutoff, float dt)
        {
            float tau = 1.0f / (2 * Mathf.PI * cutoff);
            return 1.0f / (1.0f + tau / dt);
        }

        public Vector3 Filter(Vector3 value)
        {
            float now = Time.time;
            if (firstTime)
            {
                firstTime = false; lastValue = value; lastTime = now;
                return value;
            }
            float dt = now - lastTime;
            if (dt <= 0) dt = 0.016f;

            Vector3 deriv = (value - lastValue) / dt;
            lastDeriv = Vector3.Lerp(lastDeriv, deriv, Alpha(dcutoff, dt));
            float cutoff = mincutoff + beta * lastDeriv.magnitude;
            Vector3 result = Vector3.Lerp(lastValue, value, Alpha(cutoff, dt));
            lastValue = result; lastTime = now;
            return result;
        }

        public void Reset() { firstTime = true; }
    }

    // --- 3. 管理器 ---
    public class HTONManager : MonoBehaviour
    {
        private const string DLL_NAME = "HTON_Core";

        [DllImport(DLL_NAME)] private static extern bool HTON_Initialize([MarshalAs(UnmanagedType.LPStr)] string serial);
        [DllImport(DLL_NAME)] private static extern int HTON_Update([In, Out] HandData[] outHands, int maxHands);
        [DllImport(DLL_NAME)] private static extern bool HTON_GetVideoFrame(IntPtr outBuf, int w, int h);
        [DllImport(DLL_NAME)] private static extern void HTON_GetStatus(StringBuilder buffer, int length);
        [DllImport(DLL_NAME)] private static extern void HTON_Shutdown();

        [Header("Camera Settings")]
        public string deviceSerial = "";
        public bool showVideoPreview = true;

        [Header("Smoothing (OneEuro)")]
        [Range(0.1f, 10f)] public float minCutoff = 1.0f;
        [Range(0.001f, 0.1f)] public float betaValue = 0.01f;

        [Header("Hand Data (Slots)")]
        [Tooltip("Slot 0: Right Hand / Marker Priority (Green spheres)")]
        public HandData rightHandData;
        [Tooltip("Slot 1: Left Hand (Yellow spheres)")]
        public HandData leftHandData;

        [Header("Calibration")]
        public HandCalibrator rightHandCalibrator;
        public HandCalibrator leftHandCalibrator;

        [Header("UI Feedback")]
        public RawImage videoDisplay;
        public Text statusDisplay; // 顯示 Marker: YES/NO

        private HandData[] m_updateBuffer = new HandData[2];
        private bool m_isInitialized = false;
        private GameObject[][] m_debugSpheres;
        private OneEuroFilter[][] m_filters;
        private Texture2D m_videoTexture;
        private IntPtr m_videoBufferPtr;
        private const int FRAME_WIDTH = 640;
        private const int FRAME_HEIGHT = 480;
        private StringBuilder m_statusBuilder = new StringBuilder(256);

  

        void Awake()
        {
            rightHandData = HandData.Create();
            leftHandData = HandData.Create();
            m_updateBuffer[0] = rightHandData;
            m_updateBuffer[1] = leftHandData;

            m_debugSpheres = new GameObject[2][];
            m_filters = new OneEuroFilter[2][];

            for (int i = 0; i < 2; i++)
            {
                m_debugSpheres[i] = new GameObject[21];
                m_filters[i] = new OneEuroFilter[21];

                for (int j = 0; j < 21; j++)
                {
                    var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    sphere.name = (i == 0) ? $"Right_J{j}" : $"Left_J{j}";
                    //sphere.transform.localScale = Vector3.one * 0.015f;
                    sphere.transform.localScale = Vector3.one * 15f;
                    if (sphere.TryGetComponent<SphereCollider>(out var c)) Destroy(c);
                    sphere.SetActive(false);
                    m_debugSpheres[i][j] = sphere;
                    sphere.GetComponent<Renderer>().material.color = (i == 0) ? Color.green : Color.yellow;

                    m_filters[i][j] = new OneEuroFilter();
                }
            }

            if (showVideoPreview)
            {
                m_videoTexture = new Texture2D(FRAME_WIDTH, FRAME_HEIGHT, TextureFormat.RGB24, false);
                m_videoBufferPtr = Marshal.AllocHGlobal(FRAME_WIDTH * FRAME_HEIGHT * 3);
            }
        }

        void Start()
        {
            try
            {
                m_isInitialized = HTON_Initialize(deviceSerial);
                if (m_isInitialized && videoDisplay != null) videoDisplay.texture = m_videoTexture;
            }
            catch (Exception e)
            {
                Debug.LogError("[HTON] Start Error: " + e.Message);
            }
        }

        void Update()
        {
            if (!m_isInitialized) return;

            // 從 DLL 獲取數據
            HTON_Update(m_updateBuffer, 2);

            // ---- [新增這段：源頭放大器 (Source Scaler)] ----
            float rawTrackerScale = 850f;
            for (int h = 0; h < 2; h++)
            {
                if (!m_updateBuffer[h].is_tracked) continue;

                // 直接放大手腕點
                m_updateBuffer[h].wrist_position.x *= rawTrackerScale;
                m_updateBuffer[h].wrist_position.y *= rawTrackerScale;
                m_updateBuffer[h].wrist_position.z *= rawTrackerScale;
                // 直接放大所有關節點
                for (int j = 0; j < 21; j++)
                {
                    m_updateBuffer[h].joint_positions[j].x *= rawTrackerScale;
                    m_updateBuffer[h].joint_positions[j].y *= rawTrackerScale;
                    m_updateBuffer[h].joint_positions[j].z *= rawTrackerScale;
                }
            }
            //----------------------------------------------------------------


            // [New Feature] Apply Calibration BEFORE copying to Inspector
            if (rightHandCalibrator != null) rightHandCalibrator.ApplyToHandData(ref m_updateBuffer[0]);
            if (leftHandCalibrator != null) leftHandCalibrator.ApplyToHandData(ref m_updateBuffer[1]);

            // 同步回 Inspector 顯示
            rightHandData = m_updateBuffer[0];
            leftHandData = m_updateBuffer[1];

            // 更新球體
            for (int i = 0; i < 2; i++)
            {
                bool show = m_updateBuffer[i].is_tracked;
                for (int j = 0; j < 21; j++)
                {
                    //if (Input.GetKeyDown("c") || HandBoneRetargeting.closeHandBall)
                    {
                        m_debugSpheres[i][j].GetComponent<Renderer>().enabled = false;
                    }

                    m_debugSpheres[i][j].SetActive(show);
                    if (show)
                    {
                        m_filters[i][j].mincutoff = minCutoff;
                        m_filters[i][j].beta = betaValue;
                        m_debugSpheres[i][j].transform.position = m_filters[i][j].Filter(m_updateBuffer[i].joint_positions[j].ToUnity());
                    }
                    else
                    {
                        m_filters[i][j].Reset();
                    }
                }
            }

            // 更新預覽圖
            if (showVideoPreview && m_videoTexture != null && videoDisplay != null)
            {
                if (HTON_GetVideoFrame(m_videoBufferPtr, FRAME_WIDTH, FRAME_HEIGHT))
                {
                    m_videoTexture.LoadRawTextureData(m_videoBufferPtr, FRAME_WIDTH * FRAME_HEIGHT * 3);
                    m_videoTexture.Apply();
                }
            }

            // 更新狀態看板 (Marker 偵測狀況)
            if (statusDisplay != null && Time.frameCount % 5 == 0)
            {
                HTON_GetStatus(m_statusBuilder, m_statusBuilder.Capacity);
                statusDisplay.text = m_statusBuilder.ToString();
            }
        }

        void OnApplicationQuit()
        {
            if (m_isInitialized) HTON_Shutdown();
            if (m_videoBufferPtr != IntPtr.Zero) Marshal.FreeHGlobal(m_videoBufferPtr);
        }
    }
}
