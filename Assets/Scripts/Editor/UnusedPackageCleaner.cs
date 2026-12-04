using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

public static class UnusedPackageCleaner
{
    private static readonly string[] UnusedPackages =
    {
        "com.unity.multiplayer.center",
        "com.unity.progrids",
        "com.unity.timeline",
        "com.unity.testtools.codecoverage",
        "com.unity.editorcoroutines",
    };

    private static ListRequest listRequest;
    private static AddAndRemoveRequest removeRequest;
    private static List<string> pendingRemoval;

    [MenuItem("LELDOOM/Tools/Remove Unused Packages")]
    public static void RemoveUnusedPackages()
    {
        if (listRequest != null || removeRequest != null)
        {
            Debug.LogWarning("[LELDOOM] Package cleanup is already in progress.");
            return;
        }

        listRequest = Client.List(true);
        EditorApplication.update += OnListUpdate;
    }

    private static void OnListUpdate()
    {
        if (listRequest == null || !listRequest.IsCompleted) return;

        EditorApplication.update -= OnListUpdate;
        var req = listRequest;
        listRequest = null;

        if (req.Status != StatusCode.Success)
        {
            Debug.LogError($"[LELDOOM] Failed to list packages: {req.Error?.message}");
            return;
        }

        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pkg in req.Result)
        {
            installed.Add(pkg.name);
        }

        pendingRemoval = new List<string>();
        foreach (string id in UnusedPackages)
        {
            if (installed.Contains(id))
                pendingRemoval.Add(id);
        }

        if (pendingRemoval.Count == 0)
        {
            EditorUtility.DisplayDialog("Unused Packages", "All listed unused packages are already removed.", "OK");
            return;
        }

        string listText = string.Join("\n - ", pendingRemoval);
        if (!EditorUtility.DisplayDialog(
            "Remove Unused Packages",
            $"Remove {pendingRemoval.Count} unused package(s) via Unity Package Manager?\n\n - {listText}",
            "Remove",
            "Cancel"))
        {
            pendingRemoval = null;
            return;
        }

        removeRequest = Client.AddAndRemove(null, pendingRemoval.ToArray());
        EditorApplication.update += OnRemoveUpdate;
    }

    private static void OnRemoveUpdate()
    {
        if (removeRequest == null || !removeRequest.IsCompleted) return;

        EditorApplication.update -= OnRemoveUpdate;
        var req = removeRequest;
        removeRequest = null;

        if (req.Status == StatusCode.Success)
        {
            string summary = $"Removed {pendingRemoval.Count} unused package(s): {string.Join(", ", pendingRemoval)}";
            Debug.Log($"[LELDOOM] {summary}");
            EditorUtility.DisplayDialog("Unused Packages Removed", summary, "OK");
        }
        else
        {
            Debug.LogError($"[LELDOOM] Failed to remove unused packages: {req.Error?.message}");
        }

        pendingRemoval = null;
    }
}
