//using System.Collections;
//using System.Collections.Generic;
//using UnityEngine;
//using System.Runtime.InteropServices;
//using System;
//using System.Reflection;
//using HTON.Core; // Ensure you have HTON.Core namespace available

//public class CottonSwabDriver : MonoBehaviour
//{
//    [Header("Mode Selection")]
//    [Tooltip("If TRUE, uses HTON Camera (via HTONManager). If FALSE, opens own Camera (Internal).")]
//    public bool useHTONBridge = false;

//    [Header("HTON Integration (Bridge Mode)")]
//    public HTONManager htonManager;

//    [Header("DLL Configuration")]
//    private const string DLL_NAME = "TrackerDLL";
//    private const string HTON_DLL_NAME = "HTON_Core";

//    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
//    private static extern void InitializeTracker([MarshalAs(UnmanagedType.I1)] bool external_mode);

//    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
//    private static extern void GetTargetPosition(out float x, out float y, out float z);

//    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
//    private static extern void CloseTracker();

//    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
//    private static extern void ProcessFrame(int width, int height, IntPtr colorData, IntPtr depthData);

//    [DllImport(HTON_DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
//    private static extern bool HTON_GetDepthFrame(IntPtr outBuf, int w, int h);

//    [Header("Settings")]
//    public float scaleFactor = 1.0f;
//    public bool flipX = true;
//    public Vector3 offset = Vector3.zero;

//    [Header("Target Data")]
//    public Vector3 targetPosition;

//    // Bridge Buffers
//    private IntPtr depthBufferPtr;
//    private int currentWidth = 640;
//    private int currentHeight = 480;
//    private FieldInfo videoBufferField;
//    private (int, int)[] resolutions = new (int, int)[] { (640, 480), (1280, 720), (848, 480), (424, 240) };
//    private bool resolutionLocked = false;
//    private bool isInitialized = false;

//    void Awake()
//    {
//        Debug.Log("[Driver] Awake: Initializing Environment...");
//        SetupPythonEnvironment();
//    }

//    void Start()
//    {
//        Debug.Log("[Driver] Start: Launching Tracker...");

//        if (useHTONBridge)
//        {
//            StartBridgeMode();
//        }
//        else
//        {
//            StartInternalMode();
//        }
//    }

//    void SetupPythonEnvironment()
//    {
//        string scriptPath = "";
//        string projectRoot = System.IO.Directory.GetCurrentDirectory();
//        string rootFilePath = System.IO.Path.Combine(projectRoot, "swab_backend.py");

//        // --- AUTO-DEPLOY START ---
//        // Force overwrite the Unity project's script with the master copy from source
//        string masterSourcePath = @"d:\Inejection\AICottonSwabTracker\CottonSwabTracker_DLL\swab_backend.py";
//        if (System.IO.File.Exists(masterSourcePath))
//        {
//            try
//            {
//                System.IO.File.Copy(masterSourcePath, rootFilePath, true);
//                Debug.Log($"[Driver] <color=cyan>Auto-Deployed Updated Backend from Source: {masterSourcePath}</color>");
//            }
//            catch (System.Exception ex)
//            {
//                Debug.LogError($"[Driver] Auto-Deploy Failed: {ex.Message}");
//            }
//        }
//        else
//        {
//            Debug.LogWarning($"[Driver] Master Source not found at {masterSourcePath}. Skipping Auto-Deploy.");
//        }
//        // --- AUTO-DEPLOY END ---

//        // Priority 1: Project Root
//        if (System.IO.File.Exists(rootFilePath))
//        {
//            scriptPath = projectRoot;
//            Debug.Log($"[Driver] <color=green>Found Python Backend in Project Root: {rootFilePath}</color>");

//            // --- VERIFICATION: PRINT FILE HEADER ---
//            try
//            {
//                string[] lines = System.IO.File.ReadAllLines(rootFilePath);
//                if (lines.Length > 0) Debug.Log($"[Driver] File Header Line 1: {lines[0]}");
//            }
//            catch { }
//            // ---------------------------------------
//        }
//        else
//        {
//            // Priority 2: Assets
//            Debug.LogWarning($"[Driver] swab_backend.py NOT found in Project Root. Searching Assets...");
//            var files = System.IO.Directory.GetFiles(Application.dataPath, "swab_backend.py", System.IO.SearchOption.AllDirectories);
//            if (files.Length > 0)
//            {
//                scriptPath = System.IO.Path.GetDirectoryName(files[0]);
//                Debug.Log($"[Driver] Found Python Backend in Assets: {scriptPath}");
//            }
//            else
//            {
//                Debug.LogError("[Driver] <color=red>CRITICAL: 'swab_backend.py' NOT FOUND! Tracker will fail.</color>");
//            }
//        }

//        string currentPath = System.Environment.GetEnvironmentVariable("PYTHONPATH") ?? "";
//        string newPath = currentPath;

//        if (!newPath.Contains(projectRoot)) newPath = projectRoot + ";" + newPath;
//        if (!string.IsNullOrEmpty(scriptPath) && !newPath.Contains(scriptPath))
//        {
//            newPath = scriptPath + ";" + newPath;
//        }

//        System.Environment.SetEnvironmentVariable("PYTHONPATH", newPath);
//        UnityEngine.Debug.Log($"[Driver] Final PYTHONPATH: {newPath}");
//    }



//    void StartInternalMode()
//    {
//        try
//        {
//            Debug.Log("[Driver] Initializing TrackerDLL (Internal Mode)...");
//            InitializeTracker(false);
//            isInitialized = true;
//            Debug.Log("[Driver] <color=green>TrackerDLL Initialized (Internal Mode).</color>");
//        }
//        catch (System.Exception e)
//        {
//            Debug.LogError($"[Driver] Failed to initialize tracker (Internal): {e.Message}");
//        }
//    }

//    void StartBridgeMode()
//    {
//        Debug.Log("[Driver] Initializing TrackerDLL (Bridge Mode via HTON)...");

//        // 1. Force Init DLL First
//        try
//        {
//            InitializeTracker(true); // External = true
//            isInitialized = true;
//            Debug.Log("[Driver] <color=green>TrackerDLL Initialized (External Mode).</color>");
//        }
//        catch (System.Exception e)
//        {
//            Debug.LogError($"[Driver] Failed to initialize tracker (External): {e.Message}");
//            return;
//        }

//        // 2. Setup Buffers & HTON Link
//        depthBufferPtr = Marshal.AllocHGlobal(1920 * 1080 * 2);

//        if (htonManager == null) htonManager = FindObjectOfType<HTONManager>();

//        if (htonManager != null)
//        {
//            Type type = typeof(HTONManager);
//            videoBufferField = type.GetField("m_videoBufferPtr", BindingFlags.NonPublic | BindingFlags.Instance);
//            if (videoBufferField != null)
//            {
//                Debug.Log("[Driver] <color=green>HTONManager Linked Successfully.</color>");
//            }
//            else
//            {
//                Debug.LogError("[Driver] FATAL: 'm_videoBufferPtr' not found in HTONManager.");
//            }
//        }
//        else
//        {
//            Debug.LogWarning("[Driver] HTONManager not found yet. Will keep looking...");
//        }
//    }

//    void Update()
//    {
//        if (!isInitialized) return;

//        try
//        {
//            if (useHTONBridge)
//            {
//                UpdateBridge();
//            }

//            ApplyTrackingData();
//        }
//        catch (System.Exception)
//        {
//            // Suppress
//        }
//    }

//    void UpdateBridge()
//    {
//        if (htonManager == null)
//        {
//            htonManager = FindObjectOfType<HTONManager>();
//            if (htonManager != null)
//            {
//                // Late binding if HTON spawns late
//                Type type = typeof(HTONManager);
//                videoBufferField = type.GetField("m_videoBufferPtr", BindingFlags.NonPublic | BindingFlags.Instance);
//            }
//            return;
//        }

//        if (videoBufferField == null) return;

//        IntPtr colorPtr = (IntPtr)videoBufferField.GetValue(htonManager);
//        if (colorPtr == IntPtr.Zero) return;

//        bool hasDepth = false;

//        if (!resolutionLocked)
//        {
//            foreach (var res in resolutions)
//            {
//                if (HTON_GetDepthFrame(depthBufferPtr, res.Item1, res.Item2))
//                {
//                    currentWidth = res.Item1;
//                    currentHeight = res.Item2;
//                    resolutionLocked = true;
//                    hasDepth = true;
//                    Debug.Log($"[Driver] Resolution Locked: {currentWidth}x{currentHeight}");
//                    break;
//                }
//            }
//        }
//        else
//        {
//            hasDepth = HTON_GetDepthFrame(depthBufferPtr, currentWidth, currentHeight);
//        }

//        if (hasDepth)
//        {
//            // Debug.Log("[Driver] Depth Frame Acquired. Processing..."); 
//            ProcessFrame(currentWidth, currentHeight, colorPtr, depthBufferPtr);
//        }
//        else
//        {
//             // Debug.LogWarning("[Driver] No Depth Frame!");
//        }
//    }

//    void ApplyTrackingData()
//    {
//        float tx, ty, tz;
//        GetTargetPosition(out tx, out ty, out tz);

//        // DEBUG: Print raw coordinates
//        if (tx != 0 || ty != 0 || tz != 0)
//        {
//             Debug.Log($"[Driver] Tracker Data: ({tx:F3}, {ty:F3}, {tz:F3})");
//        }

//        // Only process valid data (tz > 0)
//        if (tz > 0)
//        {
//            Vector3 pos = new Vector3(tx, -ty, tz) * scaleFactor;
//            if (flipX) pos.x = -pos.x;
//            targetPosition = pos + offset;
//            transform.position = targetPosition;
//        }
//    }

//    void OnApplicationQuit()
//    {
//        CloseTracker();
//        if (depthBufferPtr != IntPtr.Zero) Marshal.FreeHGlobal(depthBufferPtr);
//    }
//}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Runtime.InteropServices;
using System;
using System.Reflection;
using UnityEngine.EventSystems; // Required for Click Events
using UnityEngine.UI; // Required for RawImage
using HTON.Core; // Ensure you have HTON.Core namespace available

public class CottonSwabDriver : MonoBehaviour
{
    [Header("Mode Selection")]
    [Tooltip("If TRUE, uses HTON Camera (via HTONManager). If FALSE, opens own Camera (Internal).")]
    public bool useHTONBridge = false;

    [Header("HTON Integration (Bridge Mode)")]
    public HTONManager htonManager;

    [Header("DLL Configuration")]
    private const string DLL_NAME = "TrackerDLL";
    private const string HTON_DLL_NAME = "HTON_Core";

    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
    private static extern void InitializeTracker([MarshalAs(UnmanagedType.I1)] bool external_mode);

    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
    private static extern void GetTargetPosition(out float x, out float y, out float z);

    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
    private static extern void CloseTracker();

    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
    private static extern void ProcessFrame(int width, int height, IntPtr colorData, IntPtr depthData);

    [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
    private static extern void PickColor(int x, int y); // <--- ADDED

    [DllImport(HTON_DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
    private static extern bool HTON_GetDepthFrame(IntPtr outBuf, int w, int h);


    [Header("Settings")]
    public float scaleFactor = 1.0f;
    public bool flipX = true;
    public Vector3 offset = Vector3.zero;

    [Header("Calibration System")]
    public CottonSwabCalibrator calibrator;

    [Header("Target Data")]
    public Vector3 targetPosition;

    // --- Calibration Support: Expose raw tracker data ---
    public Vector3 GetRawTrackerPosition()
    {
        float tx, ty, tz;
        GetTargetPosition(out tx, out ty, out tz);
        return new Vector3(tx, -ty, tz);
    }

    // Bridge Buffers
    private IntPtr depthBufferPtr;
    private int currentWidth = 640;
    private int currentHeight = 480;
    private FieldInfo videoBufferField;
    private (int, int)[] resolutions = new (int, int)[] { (640, 480), (1280, 720), (848, 480), (424, 240) };
    private bool resolutionLocked = false;
    private bool isInitialized = false;

    void Awake()
    {
        Debug.Log("[Driver] Awake: Initializing Environment...");
        SetupPythonEnvironment();
    }

    void Start()
    {
        Debug.Log("[Driver] Start: Launching Tracker...");

        if (useHTONBridge)
        {
            StartBridgeMode();
        }
        else
        {
            StartInternalMode();
        }
    }

    void SetupPythonEnvironment()
    {
        string scriptPath = "";
        string projectRoot = System.IO.Directory.GetCurrentDirectory();
        string rootFilePath = System.IO.Path.Combine(projectRoot, "swab_backend.py");

        // --- AUTO-DEPLOY START ---
        // Force overwrite the Unity project's script with the master copy from source
        string masterSourcePath = @"d:\Inejection\AICottonSwabTracker\CottonSwabTracker_DLL\swab_backend.py";
        if (System.IO.File.Exists(masterSourcePath))
        {
            try
            {
                System.IO.File.Copy(masterSourcePath, rootFilePath, true);
                Debug.Log($"[Driver] <color=cyan>Auto-Deployed Updated Backend from Source: {masterSourcePath}</color>");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Driver] Auto-Deploy Failed: {ex.Message}");
            }
        }
        else
        {
            Debug.LogWarning($"[Driver] Master Source not found at {masterSourcePath}. Skipping Auto-Deploy.");
        }
        // --- AUTO-DEPLOY END ---

        // Priority 1: Project Root
        if (System.IO.File.Exists(rootFilePath))
        {
            scriptPath = projectRoot;
            Debug.Log($"[Driver] <color=green>Found Python Backend in Project Root: {rootFilePath}</color>");

            // --- VERIFICATION: PRINT FILE HEADER ---
            try
            {
                string[] lines = System.IO.File.ReadAllLines(rootFilePath);
                if (lines.Length > 0) Debug.Log($"[Driver] File Header Line 1: {lines[0]}");
            }
            catch { }
            // ---------------------------------------
        }
        else
        {
            // Priority 2: Assets
            Debug.LogWarning($"[Driver] swab_backend.py NOT found in Project Root. Searching Assets...");
            var files = System.IO.Directory.GetFiles(Application.dataPath, "swab_backend.py", System.IO.SearchOption.AllDirectories);
            if (files.Length > 0)
            {
                scriptPath = System.IO.Path.GetDirectoryName(files[0]);
                Debug.Log($"[Driver] Found Python Backend in Assets: {scriptPath}");
            }
            else
            {
                Debug.LogError("[Driver] <color=red>CRITICAL: 'swab_backend.py' NOT FOUND! Tracker will fail.</color>");
            }
        }

        string currentPath = System.Environment.GetEnvironmentVariable("PYTHONPATH") ?? "";
        string newPath = currentPath;

        if (!newPath.Contains(projectRoot)) newPath = projectRoot + ";" + newPath;
        if (!string.IsNullOrEmpty(scriptPath) && !newPath.Contains(scriptPath))
        {
            newPath = scriptPath + ";" + newPath;
        }

        System.Environment.SetEnvironmentVariable("PYTHONPATH", newPath);
        UnityEngine.Debug.Log($"[Driver] Final PYTHONPATH: {newPath}");
    }



    void StartInternalMode()
    {
        try
        {
            Debug.Log("[Driver] Initializing TrackerDLL (Internal Mode)...");
            InitializeTracker(false);
            isInitialized = true;
            Debug.Log("[Driver] <color=green>TrackerDLL Initialized (Internal Mode).</color>");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[Driver] Failed to initialize tracker (Internal): {e.Message}");
        }
    }

    void StartBridgeMode()
    {
        Debug.Log("[Driver] Initializing TrackerDLL (Bridge Mode via HTON)...");

        // 1. Force Init DLL First
        try
        {
            InitializeTracker(true); // External = true
            isInitialized = true;
            Debug.Log("[Driver] <color=green>TrackerDLL Initialized (External Mode).</color>");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[Driver] Failed to initialize tracker (External): {e.Message}");
            return;
        }

        // 2. Setup Buffers & HTON Link
        depthBufferPtr = Marshal.AllocHGlobal(1920 * 1080 * 2);

        if (htonManager == null) htonManager = FindObjectOfType<HTONManager>();

        if (htonManager != null)
        {
            Type type = typeof(HTONManager);
            videoBufferField = type.GetField("m_videoBufferPtr", BindingFlags.NonPublic | BindingFlags.Instance);
            if (videoBufferField != null)
            {
                Debug.Log("[Driver] <color=green>HTONManager Linked Successfully.</color>");
            }
            else
            {
                Debug.LogError("[Driver] FATAL: 'm_videoBufferPtr' not found in HTONManager.");
            }
        }
        else
        {
            Debug.LogWarning("[Driver] HTONManager not found yet. Will keep looking...");
        }
    }

    void Update()
    {
        if (!isInitialized) return;

        try
        {
            if (useHTONBridge)
            {
                UpdateBridge();
            }

            ApplyTrackingData();
        }
        catch (System.Exception)
        {
            // Suppress
        }
    }

    void UpdateBridge()
    {
        if (htonManager == null)
        {
            htonManager = FindObjectOfType<HTONManager>();
            if (htonManager != null)
            {
                // Late binding if HTON spawns late
                Type type = typeof(HTONManager);
                videoBufferField = type.GetField("m_videoBufferPtr", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            return;
        }

        if (videoBufferField == null) return;

        IntPtr colorPtr = (IntPtr)videoBufferField.GetValue(htonManager);
        if (colorPtr == IntPtr.Zero) return;

        bool hasDepth = false;

        if (!resolutionLocked)
        {
            foreach (var res in resolutions)
            {
                if (HTON_GetDepthFrame(depthBufferPtr, res.Item1, res.Item2))
                {
                    currentWidth = res.Item1;
                    currentHeight = res.Item2;
                    resolutionLocked = true;
                    hasDepth = true;
                    Debug.Log($"[Driver] Resolution Locked: {currentWidth}x{currentHeight}");
                    break;
                }
            }
        }
        else
        {
            hasDepth = HTON_GetDepthFrame(depthBufferPtr, currentWidth, currentHeight);
        }

        if (hasDepth)
        {
            ProcessFrame(currentWidth, currentHeight, colorPtr, depthBufferPtr);
        }
    }

    void ApplyTrackingData()
    {
        float tx, ty, tz;
        GetTargetPosition(out tx, out ty, out tz);

        // DEBUG: Print raw coordinates
        // Debug.Log($"[Driver] Tracker Data: ({tx:F3}, {ty:F3}, {tz:F3})");

        // Only process valid data (tz > 0)
        if (tz > 0)
        {
            // [Calibration Path] If calibrated, use the matrix directly
            if (calibrator != null && calibrator.isCalibrated)
            {
                Vector3 rawPos = new Vector3(tx, -ty, tz);
                targetPosition = calibrator.calibrationMatrix.MultiplyPoint3x4(rawPos);
                transform.position = targetPosition;
                transform.rotation = calibrator.calibrationMatrix.rotation;
            }
            // [Original Path] Uncalibrated fallback
            else
            {
                Vector3 pos = new Vector3(tx, -ty, tz) * scaleFactor;
                if (flipX) pos.x = -pos.x;
                targetPosition = pos + offset;
                transform.position = targetPosition*850;

                // --- ORIENTATION LOGIC (Relative to Hand) ---
                if (htonManager != null)
                {
                    GameObject handBone = GameObject.Find("HTON_Hand_Right/Index_1");
                    if (handBone == null) handBone = GameObject.Find("HTON_Hand_Left/Index_1");

                    if (handBone != null)
                    {
                        Vector3 handPos = handBone.transform.position;
                        Vector3 direction = targetPosition - handPos;
                        if (direction != Vector3.zero)
                        {
                            transform.rotation = Quaternion.LookRotation(direction);
                        }
                    }
                }
            }
        }
    }

    // --- UI CALIBRATION SUPPORT ---
    public void OnClickRawImage(BaseEventData data)
    {
        Debug.Log($"[Driver] OnClickRawImage Triggered! (Frame: {Time.frameCount})"); // FORCE LOG ENTRY

        PointerEventData pointerData = data as PointerEventData;
        if (pointerData == null) { Debug.LogError("[Driver] PointerData is NULL"); return; }

        // Assumes this script is on the GameObject with RawImage, OR you pass the RectTransform manually.
        // For flexibility, we try to get RectTransform from the object that was clicked.
        GameObject clickedObj = pointerData.pointerPress;
        
        // Fallback for PointerDown event (pointerPress might be null yet)
        if (clickedObj == null) clickedObj = pointerData.pointerEnter;
        if (clickedObj == null) clickedObj = pointerData.pointerCurrentRaycast.gameObject;

        if (clickedObj == null) 
        {
            Debug.LogError("[Driver] clickedObj is NULL! (RawImage detection failed)");
            return;
        }

        RectTransform rectTransform = clickedObj.GetComponent<RectTransform>();
        if (rectTransform == null)
        {
            Debug.LogError($"[Driver] clickedObj '{clickedObj.name}' has NO RectTransform!");
            return;
        }

        Vector2 localCursor;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, pointerData.position, pointerData.pressEventCamera, out localCursor))
        {
            // Normalize UV (0~1)
            // LocalPoint (0,0) is center. Width/Height needed.
            float w = rectTransform.rect.width;
            float h = rectTransform.rect.height;

            // localCursor is from (-w/2, -h/2) to (w/2, h/2)
            // Shift to (0,0) ~ (w,h)
            float uv_x = (localCursor.x + w * 0.5f) / w;
            float uv_y = (localCursor.y + h * 0.5f) / h;

            // --- RESOLUTION SYNC FIX ---
            int finalW = currentWidth;
            int finalH = currentHeight;
            
            RawImage img = clickedObj.GetComponent<RawImage>();
            if (img != null && img.texture != null)
            {
                finalW = img.texture.width;
                finalH = img.texture.height;
            }

            // Map to Python Resolution
            int pyX = (int)(uv_x * finalW);
            
            // Invert Y? Unity UI (0,0) is bottom-left. OpenCV (0,0) is top-left.
            // So pixel Y = (1 - uv_y) * finalH
            int pyY = (int)((1.0f - uv_y) * finalH);

            Debug.Log($"[Driver] Click UV=({uv_x:F2}, {uv_y:F2}) -> Python=({pyX}, {pyY}) [Res: {finalW}x{finalH}]");

            // Call DLL
            PickColor(pyX, pyY);
        }
        else
        {
             Debug.LogWarning($"[Driver] ScreenPointToLocalPoint Failed! Mouse: {pointerData.position}, Cam: {pointerData.pressEventCamera}");
        }
    }

    void OnApplicationQuit()
    {
        CloseTracker();
        if (depthBufferPtr != IntPtr.Zero) Marshal.FreeHGlobal(depthBufferPtr);
    }
}
