using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using Unity.VisualScripting;
using UnityEngine;

public class OrionWrapper : MonoBehaviour
{
    //腳本實例--避免切換場景後被銷毀導致DLL重置
    public static OrionWrapper Instance { get; private set; }
    //器械枚舉在C#也需定義--需要傳入DLL進行傳輸
    public enum SyringeType
    {
        None = -1,
        OpticalProb,
        BloodCollection,
        Injection
    };
    //場景
    [HideInInspector]
    public GameObject HandPiece;
    [HideInInspector]
    public SyringeType syringeType = SyringeType.None;
    public float rayLen = 0.1f;
    //FPS
    private const int TARGET_FPS = 30;
    //private readonly float LOOP_DELAY = 1f / TARGET_FPS;
    private Coroutine _fpsCoroutine = null;
    //DLL
    private const string DLL_FOLDER = "Plugins";
    private const string DLL_FILE_NAME = "Orion3D.dll";
    private string DLLPath;
    private IntPtr _dllHandle = IntPtr.Zero;
    //Z 校正
    [HideInInspector]
    public int[] errorIndex = new int[4];
    private float lX = 0, lY = 0, lZ = 0;
    private double[] pCalibrationPoint = new double[12];

    //Orion3D 內部函數接口
    private delegate int Initialize3DLib_Delegate(string _sDllPath);
    private Initialize3DLib_Delegate _Initialize3DLib;
    private delegate int LiveTracking_Delegate();
    private LiveTracking_Delegate _LiveTracking;
    private delegate int StopTracking_Delegate(int WouldAppShutDown);
    private StopTracking_Delegate _StopTracking;
    private delegate int SelectHandPiece_Delegate(SyringeType ChoiceSyringe);
    private SelectHandPiece_Delegate _SelectHandPiece;
    private delegate int GetOrientation_Delegate(ref float pX, ref float pY, ref float pZ,
                                                 ref float pV1_X, ref float pV1_Y, ref float pV1_Z,
                                                 ref float pV2_X, ref float pV2_Y, ref float pV2_Z);
    private GetOrientation_Delegate _GetOrientation;
    private delegate int GetZOrientation_Delegate(ref float lX, ref float lY, ref float lZ,
                                                  ref float pX, ref float pY, ref float pZ,
                                                  ref float pV1_X, ref float pV1_Y, ref float pV1_Z,
                                                  ref float pV2_X, ref float pV2_Y, ref float pV2_Z,
                                                  ref float pV3_X, ref float pV3_Y, ref float pV3_Z);
    private GetZOrientation_Delegate _GetZOrientation;
    private delegate int LoadZPara_Delegate(float[] pZPara, int nSize);
    private LoadZPara_Delegate _LoadZPara;
    private delegate int Calibration_Delegate(bool saveHands, int nCount, double[] pCalibrationData, out int pColor, [Out] int[] errroIndex, out bool IsNeedToFix, bool isRightHand);
    private Calibration_Delegate _Calibration;

    //Windows 內部函數
    [DllImport("kernel32", SetLastError = true)]
    private static extern IntPtr LoadLibrary(string lpFileName);
    [DllImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr _hModule);
    [DllImport("kernel32", SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr _hModule, string lpProcName);
    [DllImport("user32", CharSet = CharSet.Auto)]
    private static extern int MessageBox(IntPtr hWnd, String text, String caption, uint type);
    private const uint MB_OK = 0x00000000;
    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        InitializeDLL();
    }
    private void OnDestroy()
    {
        if (Instance == this)
        {
            StopLoop();
            _StopTracking(1);
            FreeDLL_Pvix();
        }
    }
    ////////////////////////////////////////////////////
    ///                30FPS 運行                    ///
    ///////////////////////////////////////////////////
    Vector3 switchVector(Vector3 init)
    {
        return new Vector3(init.x, init.z, init.y);
    }
    private IEnumerator FixedLoop()
    {
        if (_GetOrientation == null && _GetZOrientation == null)
        {
            Debug.LogError("GetOrientation 函數未載入。停止 30 FPS 循環。");
            yield break; // 結束協程
        }

        //WaitForSeconds delay = new WaitForSeconds(30);
        //WaitForSeconds delay = new WaitForSeconds(LOOP_DELAY);

        bool delay = false;

        while (true) // 無限循環，直到手動停止
        {
            if (_GetOrientation != null || _GetZOrientation != null)
            {
                if (HandPiece != null)
                {

                    float pX = 0, pY = 0, pZ = 0;
                    float v1X = 0, v1Y = 0, v1Z = 0;
                    float v2X = 0, v2Y = 0, v2Z = 0;
                    float v3X = 0, v3Y = 0, v3Z = 0;

                    Vector3 position = Vector3.zero;
                    Vector3 Unity_Right = Vector3.zero;
                    Vector3 Unity_Up = Vector3.zero;
                    Vector3 Unity_Forward = Vector3.zero;

                    int success = 0;

                    success = _GetZOrientation(ref lX, ref lY, ref lZ,
                                               ref pX, ref pY, ref pZ,
                                               ref v1X, ref v1Y, ref v1Z,
                                               ref v2X, ref v2Y, ref v2Z,
                                               ref v3X, ref v3Y, ref v3Z);

                    if (success == 1)
                    {
                        position = new Vector3(-pX, -pZ, pY);                                 //ZDeillC

                        Unity_Right = new Vector3(v1X, -v1Y, -v1Z).normalized;                //ZDrillI
                        Unity_Up = new Vector3(v2X, -v2Y, v2Z).normalized;                    //ZDrillJ
                        Unity_Forward = new Vector3(v3X, -v3Y, v3Z).normalized;               //ZDrillK

                        Unity_Up = switchVector(Unity_Up);
                        Unity_Forward = switchVector(Unity_Forward);

                        Quaternion rawRotation = Quaternion.LookRotation(Unity_Forward, Unity_Up);

                        HandPiece.transform.position = position;
                        //HandPiece.transform.right = Unity_Right;
                        //HandPiece.transform.up = Unity_Up;
                        //HandPiece.transform.forward = Unity_Forward;
                        HandPiece.transform.rotation = rawRotation * Quaternion.Euler(-90, 0, 0);

                        Debug.DrawRay(HandPiece.transform.position, HandPiece.transform.right * rayLen, Color.red);
                        Debug.DrawRay(HandPiece.transform.position, HandPiece.transform.forward * rayLen, Color.blue);
                        Debug.DrawRay(HandPiece.transform.position, HandPiece.transform.up * rayLen, Color.green);
                    }
                }
            }
            yield return delay;
        }
    }
    private void StopLoop()
    {
        if (_fpsCoroutine != null)
        {
            StopCoroutine(_fpsCoroutine);
            _fpsCoroutine = null;
        }
        else
        {
            Debug.LogWarning("光學追蹤循環未開啟");
        }
    }
    public void StartTrackingLoop()
    {
        if (_dllHandle == IntPtr.Zero)
        {
            Debug.LogError("DLL未正確初始化");

            return;
        }
        if (_fpsCoroutine == null)
        {
            _fpsCoroutine = StartCoroutine(FixedLoop());
        }
    }
    ///////////////////////////////////////////////////
    ///                DLL讀取及釋放                 ///
    ///////////////////////////////////////////////////
    private void InitializeDLL()
    {
        string pluginsPath = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins")).Replace('/', '\\');
        string currentPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process);
        if (!currentPath.Contains(pluginsPath)) // 避免重複添加
        {
            Environment.SetEnvironmentVariable("PATH", pluginsPath + ";" + currentPath, EnvironmentVariableTarget.Process);
        }

        string rawPath = Path.Combine(Application.dataPath, DLL_FOLDER, DLL_FILE_NAME);
        DLLPath = Path.GetFullPath(rawPath).Replace('/', '\\'); // 強制使用反斜線

        LoadDLL_Pvix();

        //Debug.Log($"DLLPath:{DLLPath}\n_Initialize3DLib:{_Initialize3DLib(DLLPath)}");

        int result = _Initialize3DLib(DLLPath);
        if (result == 0)
        {
            Debug.LogError("初始化光學庫失敗");
        }
        else
        {
            Debug.Log("初始化光學成功");

            float[] _zpara = new float[12];
            _LoadZPara(_zpara, _zpara.Length);
        }
    }
    private void FreeDLL_Pvix()
    {
        if (_dllHandle != IntPtr.Zero)
        {
            if (FreeLibrary(_dllHandle))
            {
                Debug.Log("DLL 釋放成功");
            }
            else
            {
                int error = Marshal.GetLastWin32Error();
                Debug.LogError($"DLL 釋放失敗(Win 32 Error{error})");
            }

            _dllHandle = IntPtr.Zero;
        }
    }
    private void LoadDLL_Pvix()
    {
        FreeDLL_Pvix();

        _dllHandle = LoadLibrary(DLLPath);
        if (_dllHandle == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            Debug.LogError($"讀取DLL失敗! 檔案路徑: {DLLPath}，(Win32 Error: {error})");
            return;
        }

        IntPtr _init3DLib = GetProcAddress(_dllHandle, "Initialize3DLib");
        if (_init3DLib == IntPtr.Zero)
        {
            Debug.LogError($"找不到函數位址'Initialize3DLib'，請檢查DLL函數名稱、類型與參數");
            FreeDLL_Pvix();
            return;
        }
        _Initialize3DLib = (Initialize3DLib_Delegate)Marshal.GetDelegateForFunctionPointer(_init3DLib, typeof(Initialize3DLib_Delegate));

        IntPtr _livetracking = GetProcAddress(_dllHandle, "LiveTracking");
        if (_livetracking == IntPtr.Zero)
        {
            Debug.LogError($"找不到函數位址'LiveTracking'，請檢查DLL函數名稱、類型與參數");
            FreeDLL_Pvix();
            return;
        }
        _LiveTracking = (LiveTracking_Delegate)Marshal.GetDelegateForFunctionPointer(_livetracking, typeof(LiveTracking_Delegate));

        IntPtr _stoptracking = GetProcAddress(_dllHandle, "STOPTracking");
        if (_stoptracking == IntPtr.Zero)
        {
            Debug.LogError($"找不到函數位址'STOPTracking'，請檢查DLL函數名稱、類型與參數");
            FreeDLL_Pvix();
            return;
        }
        _StopTracking = (StopTracking_Delegate)Marshal.GetDelegateForFunctionPointer(_stoptracking, typeof(StopTracking_Delegate));

        IntPtr _selectHandPiece = GetProcAddress(_dllHandle, "SelectHandPiece");
        if (_selectHandPiece == IntPtr.Zero)
        {
            Debug.LogError($"找不到函數位址'SelectHandPiece'，請檢查DLL函數名稱、類型與參數");
            FreeDLL_Pvix();
            return;
        }
        _SelectHandPiece = (SelectHandPiece_Delegate)Marshal.GetDelegateForFunctionPointer(_selectHandPiece, typeof(SelectHandPiece_Delegate));

        IntPtr _getorientation = GetProcAddress(_dllHandle, "GetOrientation");
        if (_getorientation == IntPtr.Zero)
        {
            Debug.LogError($"找不到函數位址'GetOrientation'，請檢查DLL函數名稱、類型與參數");
            FreeDLL_Pvix();
            return;
        }
        _GetOrientation = (GetOrientation_Delegate)Marshal.GetDelegateForFunctionPointer(_getorientation, typeof(GetOrientation_Delegate));

        IntPtr _getzorientation = GetProcAddress(_dllHandle, "GetZOrientation");
        if (_getzorientation == IntPtr.Zero)
        {
            Debug.LogError($"找不到函數位址'GetZOrientation'，請檢查DLL函數名稱、類型與參數");
            FreeDLL_Pvix();
            return;
        }
        _GetZOrientation = (GetZOrientation_Delegate)Marshal.GetDelegateForFunctionPointer(_getzorientation, typeof(GetZOrientation_Delegate));

        IntPtr _loadzpara = GetProcAddress(_dllHandle, "LoadZPara");
        if (_loadzpara == IntPtr.Zero)
        {
            Debug.LogError($"找不到函數位址'LoadZPara'，請檢查DLL函數名稱、類型與參數");
            FreeDLL_Pvix();
            return;
        }
        _LoadZPara = (LoadZPara_Delegate)Marshal.GetDelegateForFunctionPointer(_loadzpara, typeof(LoadZPara_Delegate));

        IntPtr _calibration = GetProcAddress(_dllHandle, "Calibration");
        if (_calibration == IntPtr.Zero)
        {
            Debug.LogError($"找不到函數位址'Calibration'，請檢查DLL函數名稱、類型與參數");
            FreeDLL_Pvix();
            return;
        }
        _Calibration = (Calibration_Delegate)Marshal.GetDelegateForFunctionPointer(_calibration, typeof(Calibration_Delegate));
    }
    //////////////////////////////////////////////////////
    ///                 銜接Unity                      ///
    /////////////////////////////////////////////////////
    public void SwitchHandPiece()
    {
        if (_SelectHandPiece(syringeType) == 1)
        {
            Debug.Log($"已成功將器械切換至{syringeType}");
        }
        else
        {
            Debug.LogError($"切換器械失敗");
        }
        return;
    }
    public void CaptureZCaliPoint(int _capturePointIndex)
    {
        pCalibrationPoint[_capturePointIndex * 3 + 0] = lX;
        pCalibrationPoint[_capturePointIndex * 3 + 1] = lY;
        pCalibrationPoint[_capturePointIndex * 3 + 2] = lZ;

        Debug.Log($"目前捕捉點: {pCalibrationPoint[_capturePointIndex * 3 + 0]}, {pCalibrationPoint[_capturePointIndex * 3 + 1]}, {pCalibrationPoint[_capturePointIndex * 3 + 2]}");
    }

    public void CaptureRealsense(Vector3 _capturePointIndex,int index)//realsense手部
    {
        pCalibrationPoint[index * 3 + 0] = _capturePointIndex.x;
        pCalibrationPoint[index * 3 + 1] = _capturePointIndex.y;
        pCalibrationPoint[index * 3 + 2] = _capturePointIndex.z;

        Debug.Log($"目前捕捉點: {pCalibrationPoint[index * 3 + 0]}, {pCalibrationPoint[index* 3 + 1]}, {pCalibrationPoint[index* 3 + 2]}");
    }

    public void DoZCalibration(bool savehands, bool isrightHand, out int _Color, out bool IsNeedToFix)
    {
        IsNeedToFix = false;
        errorIndex = new int[4];
        for (int i = 0; i < 4; i++)
        {
            errorIndex[i] = -1;
        }
        int result = _Calibration(savehands, 4, pCalibrationPoint, out _Color, errorIndex, out IsNeedToFix, isrightHand);
        return;
    }
    public void OnCallTest()
    {
        Debug.Log("這是從手勢腳本呼叫。");
    }
    ///////////////////////////////////////////////////
    ///                測試訊息用                    ///
    ///////////////////////////////////////////////////
    public void ShowMessageBox(string message, string caption)
    {
        MessageBox(IntPtr.Zero, message, caption, MB_OK);
    }
}
