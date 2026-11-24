#if UNITY_EDITOR
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

// Tools → Roomie → Make Coursework Zip: архив для сдачи курсовой —
// Assets, Packages, ProjectSettings и папка Build с последним Roomie.apk.
static class RoomieArchive
{
    // Запускается сам после компиляции, если рядом с проектом лежит make_zip.txt (один раз)
    [InitializeOnLoadMethod]
    static void AutoRun()
    {
        string trigger = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "make_zip.txt"));
        if (File.Exists(trigger))
            EditorApplication.delayCall += () => { File.Delete(trigger); Make(); };
    }

    [MenuItem("Tools/Roomie/Make Coursework Zip")]
    static void Make()
    {
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string repo = Path.GetFullPath(Path.Combine(project, ".."));
        string apk = Path.Combine(project, "Builds", "Roomie.apk");
        string zipPath = Path.Combine(repo, "Roomie_coursework.zip");
        if (!File.Exists(apk)) { Debug.LogError("[Roomie] Нет Builds/Roomie.apk — сначала соберите игру"); return; }

        AssetDatabase.SaveAssets();
        if (File.Exists(zipPath)) File.Delete(zipPath);
        int count = 0;
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (var folder in new[] { "Assets", "Packages", "ProjectSettings" })
            {
                string dir = Path.Combine(project, folder);
                foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(file).StartsWith("RoomieArchive.cs")) continue;   // сам этот служебный скрипт не нужен
                    string entry = folder + "/" + Path.GetRelativePath(dir, file).Replace('\\', '/');
                    zip.CreateEntryFromFile(file, entry, System.IO.Compression.CompressionLevel.Optimal);
                    count++;
                }
            }
            zip.CreateEntryFromFile(apk, "Build/Roomie.apk", System.IO.Compression.CompressionLevel.Optimal);
            count++;
        }
        long mb = new FileInfo(zipPath).Length / (1024 * 1024);
        Debug.Log($"[Roomie] Архив готов: {zipPath}, файлов {count}, {mb} МБ, APK от {File.GetLastWriteTime(apk):dd.MM.yyyy HH:mm}");
    }
}
#endif
