using UnityEngine;

public class PlayerItemSpawn : MonoBehaviour
{
    [SerializeField] private Transform spawnPoint;

    public Transform SpawnPoint => spawnPoint;
}