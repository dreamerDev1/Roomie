#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Tools → Roomie → Build APK: собирает игру для Quest 3 в файл Builds/Roomie.apk.
// Tools → Roomie → Build And Run: то же, но сразу устанавливает и запускает на шлеме (шлем подключён по USB).
public static class BuildRoomie
{
    [MenuItem("Tools/Roomie/Build APK")]
    static void BuildApk() => Build(false);

    [MenuItem("Tools/Roomie/Build And Run on Quest")]
    static void BuildAndRun() => Build(true);

    static void Build(bool run)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
        {
            Debug.LogError("[Roomie] Не установлен модуль Android Build Support (Unity Hub → Installs → Add modules)");
            return;
        }
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

        PlayerSettings.productName = "Roomie";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.yanabystrova.roomiemr");
        // Для магазина Meta каждый загружаемый APK должен иметь новый номер версии
        if (!run) PlayerSettings.Android.bundleVersionCode++;

        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds"));
        Directory.CreateDirectory(dir);
        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Roomie.unity" },
            locationPathName = Path.Combine(dir, "Roomie.apk"),
            target = BuildTarget.Android,
            options = run ? BuildOptions.AutoRunPlayer : BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        var s = report.summary;
        if (s.result == BuildResult.Succeeded)
            Debug.Log($"[Roomie] Готово за {s.totalTime.TotalMinutes:F1} мин: {options.locationPathName}, версия {PlayerSettings.Android.bundleVersionCode}");
        else
            Debug.LogError($"[Roomie] Сборка не удалась: {s.result}, ошибок {s.totalErrors}");
    }
}
#endif
