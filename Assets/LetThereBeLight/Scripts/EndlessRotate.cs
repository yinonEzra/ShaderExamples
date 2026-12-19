using UnityEngine;

public class EndlessRotate : MonoBehaviour
{
    [Tooltip("World-space axis to rotate around. Doesn't need to be normalized.")]
    [SerializeField] private Vector3 axis = Vector3.up;
    [Tooltip("Rotation speed in degrees per second.")]
    [SerializeField] private float degreesPerSecond = 90f;

    private void Start()
    {
        // Start at a random angle around the axis so multiple instances aren't synced.
        transform.Rotate(axis.normalized, Random.Range(0f, 360f), Space.World);
    }

    private void Update()
    {
        // Rotate around the world-space axis; endless because it accumulates every frame.
        transform.Rotate(axis.normalized, degreesPerSecond * Time.deltaTime, Space.World);
    }
}
