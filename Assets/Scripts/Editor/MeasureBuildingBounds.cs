
using UnityEngine;
using UnityEditor;

public class MeasureBuildingBounds
{
    [MenuItem("Tools/Measure Building Bounds")]
    static void Measure()
    {
        // Ambil objek yang sedang dipilih di Hierarchy
        GameObject building = Selection.activeGameObject;

        if (building == null)
        {
            Debug.LogWarning("Select the building first!");
            return;
        }

        // Ambil seluruh Renderer dari objek induk dan child
        Renderer[] renderers =
            building.GetComponentsInChildren<Renderer>(true);

        if (renderers.Length == 0)
        {
            Debug.LogWarning("No renderers found!");
            return;
        }

        // Hitung gabungan batas seluruh mesh
        Bounds bounds = renderers[0].bounds;

        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }

        // Ukuran keseluruhan gedung
        Vector3 size = bounds.size;

        Debug.Log("========== BUILDING MEASUREMENT ==========");

        Debug.Log(
            $"BUILDING DIMENSIONS: " +
            $"Width (X): {size.x:F2} m | " +
            $"Height (Y): {size.y:F2} m | " +
            $"Length (Z): {size.z:F2} m"
        );

        // Posisi batas bawah dan atas gedung
        Debug.Log(
            $"Batas bawah gedung (Min Y): {bounds.min.y:F2} m"
        );

        Debug.Log(
            $"Batas atas gedung (Max Y): {bounds.max.y:F2} m"
        );

        Debug.Log(
            $"Center gedung: {bounds.center}"
        );

        // Informasi jumlah mesh
        Debug.Log(
            $"Jumlah Renderer: {renderers.Length}"
        );

        // Detail ukuran setiap mesh
        Debug.Log("========== DETAIL SETIAP MESH ==========");

        foreach (Renderer renderer in renderers)
        {
            Vector3 meshSize = renderer.bounds.size;

            Debug.Log(
                $"Mesh: {renderer.name} | " +
                $"X: {meshSize.x:F2} m | " +
                $"Y: {meshSize.y:F2} m | " +
                $"Z: {meshSize.z:F2} m | " +
                $"Min Y: {renderer.bounds.min.y:F2} m"
            );
        }

        Debug.Log("========== MEASUREMENT COMPLETE ==========");
    }
}
