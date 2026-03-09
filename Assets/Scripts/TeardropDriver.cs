using UnityEngine;

[ExecuteAlways]
public class TeardropDriver : MonoBehaviour
{
    public enum DirectionMode { FixedWorld, UseTransformForward, UseRigidbodyVelocity, TowardTarget }

    [Header("Direction")]
    public DirectionMode mode = DirectionMode.UseTransformForward;
    public Vector3 fixedWorldDirection = Vector3.forward;
    public Rigidbody rb;
    public Transform target;

    [Header("Material")]
    public Renderer rend;
    public string dirProperty = "_DirWorld";

    [Header("Optional: auto strength by speed")]
    public bool stretchBySpeed = false;
    public string stretchProperty = "_Stretch";
    public float speedToStretch = 0.2f;
    public float stretchMin = 0.0f;
    public float stretchMax = 1.5f;

    Material _mat;

    // ★★★ 1. 新增：讓 Bridge 可以讀取水滴方向 ★★★
    public Vector3 CurrentDirection { get; private set; } = Vector3.forward;

    void OnEnable()
    {
        if (!rend) rend = GetComponent<Renderer>();
        if (rend) _mat = Application.isPlaying ? rend.material : rend.sharedMaterial;
    }

    void Update()
    {
        if (!rend) return;
        if (_mat == null) _mat = Application.isPlaying ? rend.material : rend.sharedMaterial;
        if (_mat == null) return;

        Vector3 dir = Vector3.forward;

        switch (mode)
        {
            case DirectionMode.FixedWorld: dir = fixedWorldDirection; break;
            case DirectionMode.UseTransformForward: dir = transform.forward; break;
            case DirectionMode.UseRigidbodyVelocity:
                if (!rb) rb = GetComponent<Rigidbody>();
                if (rb && rb.velocity.sqrMagnitude > 0.0001f) dir = rb.velocity;
                else dir = transform.forward;
                break;
            case DirectionMode.TowardTarget:
                if (target) dir = (target.position - transform.position);
                else dir = transform.forward;
                break;
        }

        if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
        dir.Normalize();

        // ★★★ 2. 新增：更新公開屬性 ★★★
        CurrentDirection = dir;

        _mat.SetVector(dirProperty, new Vector4(dir.x, dir.y, dir.z, 0));

        if (stretchBySpeed && rb)
        {
            float stretch = Mathf.Clamp(rb.velocity.magnitude * speedToStretch, stretchMin, stretchMax);
            _mat.SetFloat(stretchProperty, stretch);
        }
    }
}