using System;
using System.IO;
using UnityEngine;

public class SC_DataLogger : MonoBehaviour
{
    private string filePath;

    void Awake()
    {
        string dir = Path.Combine(Application.persistentDataPath, "Data");
        Directory.CreateDirectory(dir);

        // Each program run gets its own file named with the session start time,
        // e.g. DroneSession_2026-03-09_14-30-00.csv
        string sessionTime = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        filePath = Path.Combine(dir, $"DroneSession_{sessionTime}.csv");

        // Always write a fresh header — this file is brand-new every run.
        File.WriteAllText(filePath, "Timestamp,RouteIndex,HAngle_deg,VAngle_deg,StopDistance_m\n");

        Debug.Log("[DataLogger] Saving data to: " + filePath);
    }

    public void LogTrial(int routeIndex, float hAngle, float vAngle, float distanceMeters)
    {
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        string line = $"{timestamp},{routeIndex},{hAngle:F1},{vAngle:F1},{distanceMeters:F3}\n";
        File.AppendAllText(filePath, line);
        Debug.Log($"[DataLogger] Logged: {line.Trim()}");
    }
}
