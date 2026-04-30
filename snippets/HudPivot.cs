// HudPivot.cs — VR Comfort HUD Pivot
//
// A naive "always face the camera" UI spins with every head movement, which
// is disorienting and tiring in VR. This pivot uses a dead-zone approach:
//
//   • The HUD stays still while the player looks freely within the threshold.
//   • Once the head drifts past the angular threshold (default 40°), the HUD
//     smoothly slides to keep the gap at exactly that angle.
//   • Only yaw is tracked — no pitch/roll, so the panel is always vertical.
//
// Attach to a pivot GameObject. Parent the HUD Canvas as a child, positioned
// forward at the desired reading distance: localPosition = (0, 0, 1.5f).

public class HudPivot : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform _headTransform;   // Main Camera (XR head)
    [SerializeField] private Transform _bodyTransform;   // Player root / Camera Rig

    [Header("Position")]
    [SerializeField] private float _heightOffset      = 0f;
    [SerializeField] private float _positionFollowSpeed = 8f;

    [Header("Lazy Rotation")]
    [Tooltip("HUD starts rotating only when the head exceeds this angle.")]
    [SerializeField] private float _angularThreshold    = 40f;
    [SerializeField] private float _rotationFollowSpeed = 3f;

    private float _targetYaw;
    private float _currentYaw;

    private void Start()
    {
        _currentYaw = _headTransform.eulerAngles.y;
        _targetYaw  = _currentYaw;
        transform.rotation = Quaternion.Euler(0f, _currentYaw, 0f);
    }

    private void LateUpdate()
    {
        // Smooth position follow — keeps the HUD at eye height as the player moves.
        Vector3 bodyPos = _bodyTransform.position;
        transform.position = Vector3.Lerp(
            transform.position,
            new Vector3(bodyPos.x, bodyPos.y + _heightOffset, bodyPos.z),
            Time.deltaTime * _positionFollowSpeed);

        LazyFollowHeadYaw();
    }

    private void LazyFollowHeadYaw()
    {
        float headYaw   = _headTransform.eulerAngles.y;
        float angleDiff = Mathf.DeltaAngle(_currentYaw, headYaw);

        // The HUD is stationary during normal head scanning.
        // It only starts sliding when the player has turned decisively.
        if (Mathf.Abs(angleDiff) > _angularThreshold)
            _targetYaw = headYaw - Mathf.Sign(angleDiff) * _angularThreshold;

        // Smooth catch-up — no snapping, no overshoot.
        _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw,
                                       Time.deltaTime * _rotationFollowSpeed);

        // Pure yaw: the panel stays perfectly upright regardless of head tilt.
        transform.rotation = Quaternion.Euler(0f, _currentYaw, 0f);
    }
}
