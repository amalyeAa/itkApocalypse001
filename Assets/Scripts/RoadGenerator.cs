
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
[RequireComponent(typeof(MeshCollider))]
public class RoadGenerator : MonoBehaviour
{
    [Header("Road Settings")]
    [Min(1f)]
    public float roadWidth = 8f;

    [Min(0.1f)]
    public float roadHeight = 0.15f;

    [Header("Path Points")]
    public List<Transform> waypoints = new List<Transform>();

    [Header("Material")]
    public Material roadMaterial;

    [ContextMenu("Generate Road")]
    public void GenerateRoad()
    {
        if (waypoints == null || waypoints.Count < 2)
        {
            Debug.LogWarning(
                "RoadGenerator membutuhkan minimal 2 waypoint.",
                this
            );
            return;
        }

        List<Vector3> leftVertices = new List<Vector3>();
        List<Vector3> rightVertices = new List<Vector3>();

        float halfWidth = roadWidth / 2f;

        for (int i = 0; i < waypoints.Count; i++)
        {
            if (waypoints[i] == null)
            {
                Debug.LogWarning("Ada waypoint yang belum diisi.", this);
                return;
            }

            Vector3 current = waypoints[i].position;
            Vector3 direction;

            if (i == 0)
            {
                direction = waypoints[i + 1].position - current;
            }
            else if (i == waypoints.Count - 1)
            {
                direction = current - waypoints[i - 1].position;
            }
            else
            {
                Vector3 before =
                    (current - waypoints[i - 1].position).normalized;

                Vector3 after =
                    (waypoints[i + 1].position - current).normalized;

                direction = (before + after).normalized;

                if (direction.sqrMagnitude < 0.001f)
                    direction = after;
            }

            direction.y = 0f;
            direction.Normalize();

            Vector3 side = Vector3.Cross(
                Vector3.up,
                direction
            ).normalized;

            leftVertices.Add(
                transform.InverseTransformPoint(
                    current - side * halfWidth
                )
            );

            rightVertices.Add(
                transform.InverseTransformPoint(
                    current + side * halfWidth
                )
            );
        }

        List<Vector3> vertices = new List<Vector3>();
        List<int> triangles = new List<int>();

        for (int i = 0; i < waypoints.Count; i++)
        {
            vertices.Add(leftVertices[i]);
            vertices.Add(rightVertices[i]);
        }

        for (int i = 0; i < waypoints.Count - 1; i++)
        {
            int index = i * 2;

            triangles.Add(index);
            triangles.Add(index + 2);
            triangles.Add(index + 1);

            triangles.Add(index + 1);
            triangles.Add(index + 2);
            triangles.Add(index + 3);
        }

        Mesh roadMesh = new Mesh();
        roadMesh.name = "Generated_Road";
        roadMesh.SetVertices(vertices);
        roadMesh.SetTriangles(triangles, 0);
        roadMesh.RecalculateNormals();
        roadMesh.RecalculateBounds();

        MeshFilter meshFilter = GetComponent<MeshFilter>();
        MeshCollider meshCollider = GetComponent<MeshCollider>();
        MeshRenderer meshRenderer = GetComponent<MeshRenderer>();

        meshFilter.sharedMesh = roadMesh;
        meshCollider.sharedMesh = null;
        meshCollider.sharedMesh = roadMesh;

        if (roadMaterial != null)
            meshRenderer.sharedMaterial = roadMaterial;
    }
}
