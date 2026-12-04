// Player builds for submission: a Windows exe and a web (WebGL) build of the Arena scene, written to
// <repo>/Builds/Windows and <repo>/Builds/Web.
//
//   menu      Combat > Build > Windows / Web / Both
//   request   a file <repo>/Builds/build-request.txt ("windows", "web" or "windows,web") is picked up
//             after the next script reload and built; the outcome goes to Builds/build-result.txt.
//             (Builds started from compiled code like this: the Input System's link.xml step reads
//             every loaded assembly's path, and dynamically compiled ones make it throw.)
//
// The web build is gzip-compressed with decompression fallback, so it runs from any static host
// (GitHub Pages, itch.io, a plain web server) without special Content-Encoding headers.
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Combat.EditorTools
{
    [InitializeOnLoad]
    public static class BuildTools
    {
        const string Scene = "Assets/Scenes/Arena.unity";
        const string ExeName = "P3_StressSouls.exe";

        static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds"));
        static string RequestFile => Path.Combine(Root, "build-request.txt");
        static string ResultFile => Path.Combine(Root, "build-result.txt");

        static BuildTools()
        {
            if (Application.isBatchMode || !File.Exists(RequestFile)) return;
            string request = File.ReadAllText(RequestFile).Trim().ToLowerInvariant();
            File.Delete(RequestFile);   // once only, even if the build throws
            EditorApplication.delayCall += () => RunRequest(request);
        }

        static void RunRequest(string request)
        {
            var log = new StringBuilder();
            try
            {
                if (request.Contains("windows")) log.AppendLine(Windows());
                if (request.Contains("web")) log.AppendLine(Web());
            }
            catch (System.Exception e)
            {
                log.AppendLine("EXCEPTION " + e);
            }
            log.AppendLine("DONE");
            File.WriteAllText(ResultFile, log.ToString());
        }

        [MenuItem("Combat/Build/Windows")]
        public static string Windows()
        {
            string result = Build(BuildTarget.StandaloneWindows64, Path.Combine(Root, "Windows", ExeName), "windows");
            foreach (var dir in Directory.GetDirectories(Path.Combine(Root, "Windows"), "*_DoNotShip"))
                Directory.Delete(dir, true);   // Burst debug symbols: not part of the game
            return result;
        }

        [MenuItem("Combat/Build/Web")]
        public static string Web()
        {
            UsePcQualityOnWeb();
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;   // works without server headers
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            string result = Build(BuildTarget.WebGL, Path.Combine(Root, "Web"), "web");
            result += "\n  " + CapPixelRatio(Path.Combine(Root, "Web", "index.html"));
            return result;
        }

        // The page renders the canvas at the screen's pixel ratio. Keep it (sharp on 1.25x / 1.5x
        // laptop screens) but cap it at 1.5, so a 2x / 3x screen doesn't render 4-9x the pixels.
        static string CapPixelRatio(string indexHtml)
        {
            if (!File.Exists(indexHtml)) return "index.html missing";
            const string anchor = "canvas.style.height = \"600px\";";
            const string line = "config.devicePixelRatio = Math.min(window.devicePixelRatio || 1, 1.5);   // P3: cap for web performance";
            string html = File.ReadAllText(indexHtml);
            if (html.Contains(line)) return "pixel ratio already capped";
            if (!html.Contains(anchor)) return "pixel ratio NOT capped (template changed)";
            File.WriteAllText(indexHtml, html.Replace(anchor, anchor + "\n        " + line));
            return "pixel ratio capped at 1.5";
        }

        [MenuItem("Combat/Build/Windows + Web")]
        public static void Both()
        {
            Debug.Log(Windows());
            Debug.Log(Web());
        }

        // The web player defaults to the "Mobile" quality level (its own URP asset: plain Forward, no
        // SSAO), on which the URP Lit bodies and walls drew nothing but their shadows. Use the "PC"
        // level, the pipeline the editor and the Windows build run.
        static void UsePcQualityOnWeb()
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (asset.Length == 0) return;
            var so = new SerializedObject(asset[0]);
            var names = QualitySettings.names;
            int pc = System.Array.IndexOf(names, "PC");
            if (pc < 0) return;
            var list = so.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < list.arraySize; i++)
            {
                var entry = list.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first").stringValue == "WebGL")
                    entry.FindPropertyRelative("second").intValue = pc;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        static string Build(BuildTarget target, string path, string label)
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
            var s = report.summary;
            var text = new StringBuilder($"{label}: {s.result} size={s.totalSize / 1048576}MB time={s.totalTime} errors={s.totalErrors} out={s.outputPath}");
            if (s.result != BuildResult.Succeeded)
                foreach (var step in report.steps)
                    foreach (var m in step.messages)
                        if (m.type == LogType.Error || m.type == LogType.Exception)
                            text.Append("\n  ").Append(m.content);
            return text.ToString();
        }
    }
}
