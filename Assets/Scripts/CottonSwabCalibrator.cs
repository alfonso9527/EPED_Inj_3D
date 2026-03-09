using UnityEngine;
using System.Collections.Generic;
using System.IO;
using System;

public class CottonSwabCalibrator : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The CottonSwabDriver providing the raw tracker data.")]
    public CottonSwabDriver driver;

    [Tooltip("4 Virtual Anchors in Unity world space (TopLeft, TopRight, BottomRight, BottomLeft).")]
    public Transform[] virtualAnchors = new Transform[4];

    [Header("Calibration Data")]
    [Tooltip("The path to the .reg or matrix file output by OrionDLL.")]
    public string matrixFilePath = "C:\\Orion3D\\ZCalibration.reg";

    [Tooltip("The path to save recorded calibration point data.")]
    public string pointDataFilePath = "C:\\PVIX_PARA\\CalibrationPoints.txt"; 
    
    [Header("Inspector Controls (Check box to trigger)")]
    [Tooltip("Check this box to record the current Tracker coordinate.")]
    public bool recordPointNow = false;
    [Tooltip("Check this box to compute the 4x4 calibration matrix.")]
    public bool computeMatrixNow = false;
    [Tooltip("Check this box to clear all recorded points.")]
    public bool clearPointsNow = false;

    [Header("Calibration State (Read Only)")]
    public List<Vector3> recordedTrackerPoints = new List<Vector3>();
    public Matrix4x4 calibrationMatrix = Matrix4x4.identity;
    public bool isCalibrated = false;

    // Debug sphere references (for cleanup)
    private List<GameObject> debugSpheres = new List<GameObject>();
    private static readonly Color[] sphereColors = { Color.red, Color.blue, Color.green, Color.yellow };

    void Start()
    {
        // Auto-load matrix on startup for persistence
        LoadMatrixFromFile();
    }

    void Update()
    {
        // UI Trigger simulation
        if (recordPointNow)
        {
            RecordPoint();
            recordPointNow = false; // Auto-reset
        }
        
        if (computeMatrixNow)
        {
            ComputeMatrix();
            computeMatrixNow = false; // Auto-reset
        }

        if (clearPointsNow)
        {
            ClearPoints();
            clearPointsNow = false; // Auto-reset
        }
    }

    // Call this to record the CottonSwab's current RENDERED position in Unity
    public void RecordPoint()
    {
        if (driver == null)
        {
            Debug.LogError("[CottonSwabCalibrator] Driver is not assigned!");
            return;
        }

        if (recordedTrackerPoints.Count >= 4)
        {
            Debug.LogWarning("[CottonSwabCalibrator] Already recorded 4 points. Please compute or clear.");
            return;
        }

        // Record the CottonSwab's actual Unity world position (after *850 scaling)
        // NOT the raw RealSense data!
        Vector3 unityPos = driver.transform.position;
        if (unityPos.sqrMagnitude < 0.001f)
        {
            Debug.LogWarning("[CottonSwabCalibrator] CottonSwab position is (0,0,0). Tracking might be lost. Point not recorded.");
            return;
        }

        recordedTrackerPoints.Add(unityPos);
        int idx = recordedTrackerPoints.Count - 1;
        Debug.Log($"[CottonSwabCalibrator] Recorded Unity Position {idx + 1}/4: {unityPos}");

        // Spawn a colored debug sphere at the recorded position
        SpawnDebugSphere(unityPos, idx);

        // When all 4 points are recorded, auto-save to file
        if (recordedTrackerPoints.Count == 4)
        {
            SavePointsToFile();
        }
    }

    public void ClearPoints()
    {
        recordedTrackerPoints.Clear();
        isCalibrated = false;
        calibrationMatrix = Matrix4x4.identity;

        // Destroy all debug spheres
        foreach (var sphere in debugSpheres)
        {
            if (sphere != null) Destroy(sphere);
        }
        debugSpheres.Clear();

        Debug.Log("[CottonSwabCalibrator] Cleared all recorded points, spheres, and reset matrix.");
    }

    private void SpawnDebugSphere(Vector3 position, int index)
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = $"CalibPoint_{index}_" + new[] { "Red", "Blue", "Green", "Yellow" }[index];
        sphere.transform.position = position;
        sphere.transform.localScale = Vector3.one * 5f; // Visible size

        // Remove collider to avoid physics interference
        var col = sphere.GetComponent<Collider>();
        if (col != null) Destroy(col);

        // Apply color
        var renderer = sphere.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material = new Material(Shader.Find("Standard"));
            renderer.material.color = sphereColors[index];
        }

        debugSpheres.Add(sphere);
        Debug.Log($"[CottonSwabCalibrator] Spawned {sphere.name} at {position}");
    }

    private void SavePointsToFile()
    {
        if (string.IsNullOrEmpty(pointDataFilePath)) return;
        string cleanPath = pointDataFilePath.Replace("\"", "").Trim();

        try
        {
            string dir = Path.GetDirectoryName(cleanPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string content = "";
            for (int i = 0; i < recordedTrackerPoints.Count; i++)
            {
                Vector3 p = recordedTrackerPoints[i];
                content += $"{p.x:F6} {p.y:F6} {p.z:F6}\n";
            }

            File.WriteAllText(cleanPath, content);
            Debug.Log($"[CottonSwabCalibrator] Saved {recordedTrackerPoints.Count} points to: {cleanPath}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[CottonSwabCalibrator] Failed to save points: {e.Message}");
        }
    }

    public void ComputeMatrix()
    {
        if (recordedTrackerPoints.Count < 4)
        {
            Debug.LogError($"[CottonSwabCalibrator] Need exactly 4 points! Currently have {recordedTrackerPoints.Count}.");
            return;
        }
        if (virtualAnchors == null || virtualAnchors.Length < 4)
        {
            Debug.LogError("[CottonSwabCalibrator] Need exactly 4 Virtual Anchors assigned!");
            return;
        }

        for (int i = 0; i < 4; i++)
        {
            if (virtualAnchors[i] == null)
            {
                Debug.LogError($"[CottonSwabCalibrator] Virtual Anchor {i} is missing!");
                return;
            }
        }

        // 1. Calculate the Transformation Matrix in pure C#
        calibrationMatrix = CalculateTransformationMatrix(recordedTrackerPoints, virtualAnchors);
        isCalibrated = true;
        
        Debug.Log($"[CottonSwabCalibrator] Successfully computed 4-Point Matrix in C#:\n{calibrationMatrix}");

        // 2. Save matrix to file for persistence (.reg format)
        SaveMatrixToFile(calibrationMatrix);
    }

    // =====================================================================
    // Kabsch Algorithm: Point-to-Point Rigid Registration
    // Computes optimal rotation R and translation T such that:
    //   v_i ≈ R * t_i + T   for all i = 0..3
    // =====================================================================
    private Matrix4x4 CalculateTransformationMatrix(List<Vector3> Trackers, Transform[] Anchors)
    {
        int n = Mathf.Min(Trackers.Count, Anchors.Length);

        // Step 1: Compute Centroids
        Vector3 centroidT = Vector3.zero;
        Vector3 centroidV = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            centroidT += Trackers[i];
            centroidV += Anchors[i].position;
        }
        centroidT /= n;
        centroidV /= n;

        Debug.Log($"[Kabsch] Centroid Tracker: {centroidT}, Centroid Virtual: {centroidV}");

        // Step 2: Center both point sets
        Vector3[] tCentered = new Vector3[n];
        Vector3[] vCentered = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            tCentered[i] = Trackers[i] - centroidT;
            vCentered[i] = Anchors[i].position - centroidV;
        }

        // Step 3: Build 3x3 Cross-Covariance Matrix H = Σ (t'_i ⊗ v'_i^T)
        // H[row, col] = Σ tCentered[i][row] * vCentered[i][col]
        float[,] H = new float[3, 3];
        for (int i = 0; i < n; i++)
        {
            H[0, 0] += tCentered[i].x * vCentered[i].x;
            H[0, 1] += tCentered[i].x * vCentered[i].y;
            H[0, 2] += tCentered[i].x * vCentered[i].z;
            H[1, 0] += tCentered[i].y * vCentered[i].x;
            H[1, 1] += tCentered[i].y * vCentered[i].y;
            H[1, 2] += tCentered[i].y * vCentered[i].z;
            H[2, 0] += tCentered[i].z * vCentered[i].x;
            H[2, 1] += tCentered[i].z * vCentered[i].y;
            H[2, 2] += tCentered[i].z * vCentered[i].z;
        }

        Debug.Log($"[Kabsch] H Matrix:\n  [{H[0,0]:F4}, {H[0,1]:F4}, {H[0,2]:F4}]\n  [{H[1,0]:F4}, {H[1,1]:F4}, {H[1,2]:F4}]\n  [{H[2,0]:F4}, {H[2,1]:F4}, {H[2,2]:F4}]");

        // Step 4: Extract Rotation via Iterative Polar Decomposition
        // R = H * (H^T * H)^(-1/2) ≈ iterativeOrthogonalize(H)
        // Newton's method: R_{k+1} = 0.5 * (R_k + R_k^{-T})
        Matrix4x4 R4 = Matrix4x4.identity;
        R4[0, 0] = H[0, 0]; R4[0, 1] = H[0, 1]; R4[0, 2] = H[0, 2];
        R4[1, 0] = H[1, 0]; R4[1, 1] = H[1, 1]; R4[1, 2] = H[1, 2];
        R4[2, 0] = H[2, 0]; R4[2, 1] = H[2, 1]; R4[2, 2] = H[2, 2];

        for (int iter = 0; iter < 50; iter++)
        {
            Matrix4x4 invT = R4.inverse.transpose;
            Matrix4x4 nextR = Matrix4x4.identity;
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    nextR[r, c] = 0.5f * (R4[r, c] + invT[r, c]);
            nextR[3, 3] = 1f;

            // Convergence check
            float diff = 0;
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    diff += Mathf.Abs(nextR[r, c] - R4[r, c]);
            R4 = nextR;
            if (diff < 1e-7f) break;
        }

        // Ensure proper rotation (det = +1, not reflection)
        float det = R4[0, 0] * (R4[1, 1] * R4[2, 2] - R4[1, 2] * R4[2, 1])
                  - R4[0, 1] * (R4[1, 0] * R4[2, 2] - R4[1, 2] * R4[2, 0])
                  + R4[0, 2] * (R4[1, 0] * R4[2, 1] - R4[1, 1] * R4[2, 0]);
        if (det < 0)
        {
            // Flip the column with smallest singular value (approximate: flip col 2)
            R4[0, 2] = -R4[0, 2];
            R4[1, 2] = -R4[1, 2];
            R4[2, 2] = -R4[2, 2];
            Debug.LogWarning("[Kabsch] Detected reflection, flipped to proper rotation.");
        }

        Debug.Log($"[Kabsch] Rotation (det={det:F4}):\n  [{R4[0,0]:F4}, {R4[0,1]:F4}, {R4[0,2]:F4}]\n  [{R4[1,0]:F4}, {R4[1,1]:F4}, {R4[1,2]:F4}]\n  [{R4[2,0]:F4}, {R4[2,1]:F4}, {R4[2,2]:F4}]");

        // Step 5: Umeyama Scale Factor
        // s = variance_virtual / variance_tracker (optimal uniform scale)
        float varianceT = 0f;
        float varianceV = 0f;
        for (int i = 0; i < n; i++)
        {
            varianceT += tCentered[i].sqrMagnitude;
            varianceV += vCentered[i].sqrMagnitude;
        }
        float scale = (varianceT > 1e-10f) ? Mathf.Sqrt(varianceV / varianceT) : 1f;

        Debug.Log($"[Kabsch/Umeyama] Scale Factor: {scale:F4} (VarV={varianceV:F2}, VarT={varianceT:F2})");

        // Step 6: Build Scaled Rotation Matrix (s * R)
        Matrix4x4 sR = Matrix4x4.identity;
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
                sR[r, c] = scale * R4[r, c];
        sR[3, 3] = 1f;

        // Step 7: Compute Translation = centroidV - s * R * centroidT
        Vector3 rotatedScaledCentroidT = sR.MultiplyPoint3x4(centroidT);
        Vector3 translation = centroidV - rotatedScaledCentroidT;

        Debug.Log($"[Kabsch/Umeyama] Translation: {translation}");

        // Step 8: Assemble final 4x4 Matrix (s*R + Translation)
        Matrix4x4 result = sR;
        result[0, 3] = translation.x;
        result[1, 3] = translation.y;
        result[2, 3] = translation.z;
        result[3, 3] = 1f;

        return result;
    }

    private void SaveMatrixToFile(Matrix4x4 m)
    {
        if (string.IsNullOrEmpty(matrixFilePath)) return;
        matrixFilePath = matrixFilePath.Replace("\"", "").Trim(); // Sanitize pasted quotes
        
        try
        {
            // Ensure directory exists
            string dir = Path.GetDirectoryName(matrixFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            // Write 3x4 matrix matching Orion .reg format (Column-major logic by hand)
            // m00 m01 m02 m03
            // m10 m11 m12 m13
            // m20 m21 m22 m23
            string content = "";
            for (int row = 0; row < 3; row++)
            {
                content += $"{m[row, 0]:F6} {m[row, 1]:F6} {m[row, 2]:F6} {m[row, 3]:F6}\n";
            }
            
            File.WriteAllText(matrixFilePath, content);
            Debug.Log($"[CottonSwabCalibrator] Saved Calibration Matrix to: {matrixFilePath}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[CottonSwabCalibrator] Failed to save Matrix to file: {e.Message}");
        }
    }

    public void LoadMatrixFromFile()
    {
        if (!string.IsNullOrEmpty(matrixFilePath))
            matrixFilePath = matrixFilePath.Replace("\"", "").Trim(); // Sanitize pasted quotes

        if (string.IsNullOrEmpty(matrixFilePath) || !File.Exists(matrixFilePath))
        {
            Debug.LogWarning($"[CottonSwabCalibrator] Matrix file not found at: {matrixFilePath}. Defaulting to Identity Matrix.");
            calibrationMatrix = Matrix4x4.identity;
            isCalibrated = false;
            return;
        }

        try
        {
            string rawData = File.ReadAllText(matrixFilePath);
            string[] lines = rawData.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            
            // Orion .reg files typically contain 4 groups of 3 numbers (I, J, K, C vectors corresponding to columns 0,1,2,3)
            // Example format parsing based on HandCalibrator's approach:
            if (lines.Length >= 3)
            {
                string[][] matrixLines = new string[lines.Length][];
                for (int i = 0; i < lines.Length; i++)
                {
                    matrixLines[i] = lines[i].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                }

                Matrix4x4 m = Matrix4x4.identity;

                // Attempt to parse the 3 rows and 4 columns
                for (int col = 0; col < 4; col++)
                {
                    for (int row = 0; row < 3; row++)
                    {
                        if (row < matrixLines.Length && col < matrixLines[row].Length)
                        {
                            if (float.TryParse(matrixLines[row][col], out float val))
                            {
                                m[row, col] = val;
                            }
                        }
                    }
                }
                
                // M[3, 3] is already 1 from Matrix4x4.identity
                calibrationMatrix = m;
                isCalibrated = true;
                Debug.Log($"[CottonSwabCalibrator] Successfully loaded Matrix from file:\n{calibrationMatrix}");
            }
            else
            {
                Debug.LogWarning("[CottonSwabCalibrator] File format invalid (not enough lines). Defaulting to Identity Matrix.");
                calibrationMatrix = Matrix4x4.identity;
                isCalibrated = false;
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[CottonSwabCalibrator] Error parsing matrix file: {e.Message}");
            calibrationMatrix = Matrix4x4.identity;
            isCalibrated = false;
        }
    }
}
