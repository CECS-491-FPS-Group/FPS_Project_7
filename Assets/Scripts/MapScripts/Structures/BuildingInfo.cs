using UnityEngine;

/// <summary>Where a procedural building's entrance and clear floor spots are, in the building's local space.</summary>
public class BuildingInfo : MonoBehaviour
{
    public Vector3 frontDoor;
    public Vector3 entry;
    public Vector3[] standPoints = new Vector3[0];
    public float doorWidth;
    public float doorHeight;
    public int floors;
    public bool ruined;
}
