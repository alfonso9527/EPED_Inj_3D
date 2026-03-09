using UnityEngine;

public class DropletBridge : MonoBehaviour
{
    [Header("Target")]
    public Transform target;

    [Header("Settings")]
    public float radius = 0.004f;
    public float visualOffsetZ = 0.0f; // 前後微調

    // 用來修正 Unity Cylinder 躺著的問題 (轉 90 度立起來)
    private Quaternion axisFix = Quaternion.Euler(90, 0, 0);

    void LateUpdate()
    {
        if (!target) return;

        // 1. 取得世界座標
        Vector3 startPos = transform.parent.position; // 水滴中心
        Vector3 endPos = target.position;             // 手位置

        // 2. 計算方向向量
        Vector3 delta = endPos - startPos;
        float dist = delta.magnitude;
        float finalLength = dist - visualOffsetZ;

        // 3. 設定旋轉 (最穩定的寫法)
        if (dist > 0.0001f)
        {
            // 先看著目標 (Z軸對齊)，然後再轉 90 度 (讓 Y 軸對齊)
            transform.rotation = Quaternion.LookRotation(delta) * axisFix;
        }

        // 4. 設定位置 (世界座標中點)
        Vector3 midPoint = (startPos + endPos) * 0.5f;
        // 沿著目前的朝向 (Y軸) 推移
        transform.position = midPoint + transform.up * (visualOffsetZ * 0.5f);

        // 5. 設定縮放 (抵銷爸爸縮放)
        Vector3 parentScale = transform.parent.lossyScale;
        Vector3 s = transform.localScale;

        s.x = radius / parentScale.x;
        s.z = radius / parentScale.z;
        s.y = (finalLength * 0.5f) / parentScale.y;

        transform.localScale = s;
    }
}