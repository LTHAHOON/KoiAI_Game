// Unity 6 Editor-only. Read-only build callback instrumentation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;

namespace KoiAI.EditorTools
{
    [Serializable] internal class VariantBucket
    {
        public string shader, pass, stage, platform;
        public long early, late;
        public List<VariantCount> keywords = new List<VariantCount>();
        public List<VariantCount> families = new List<VariantCount>();
        [NonSerialized] public Dictionary<string, VariantCount> keywordMap = new Dictionary<string, VariantCount>();
        [NonSerialized] public Dictionary<string, VariantCount> familyMap = new Dictionary<string, VariantCount>();
    }
    [Serializable] internal class VariantCount { public string name; public long on; public long off; }
    [Serializable] internal class VariantReport
    {
        public string target, date, status;
        public List<VariantBucket> rows = new List<VariantBucket>();
    }
    internal static class VariantCapture
    {
        internal const string EnabledKey = "KoiAI.VariantAnalyzer.Enabled";
        internal static readonly string PathName = Path.Combine("Library", "KoiAIShaderVariantReport.json");
        internal static bool active;
        internal static VariantReport report;
        static readonly Dictionary<string, VariantBucket> buckets = new Dictionary<string, VariantBucket>();
        internal static void Begin(BuildReport build)
        {
            active = EditorPrefs.GetBool(EnabledKey, false);
            if (!active) return;
            buckets.Clear();
            report = new VariantReport { target = build.summary.platform.ToString(), date = DateTime.Now.ToString("s"), status = "Capture in progress / incomplete" };
            Save();
        }
        internal static void End(BuildReport build)
        {
            if (!active) return;
            active = false;
            report.status = build.summary.result.ToString();
            Save();
            Debug.Log("[KoiAI Shader Analyzer] Report: " + Path.GetFullPath(PathName));
        }
        internal static void Save()
        {
            if (report == null) return;
            Directory.CreateDirectory("Library");
            File.WriteAllText(PathName, JsonUtility.ToJson(report, true));
        }
        static string Family(string k)
        {
            if (k.Contains("PROBE_VOLUMES") || k.Contains("APV")) return "APV";
            if (k.Contains("REFLECTION_PROBE")) return "Reflection probes";
            if (k.Contains("SHADOWMASK") || k.Contains("LIGHTMAP") || k.Contains("MIXED_LIGHTING")) return "Lightmaps / mixed lighting";
            if (k.Contains("SHADOW")) return "Shadows";
            if (k.Contains("ADDITIONAL_LIGHT") || k.Contains("CLUSTER_LIGHT") || k.Contains("FORWARD_PLUS")) return "Light loops";
            if (k.Contains("OCCLUSION") && k.Contains("SCREEN_SPACE")) return "SSAO";
            if (k.Contains("LIGHT_COOKIE")) return "Light cookies";
            if (k.Contains("LIGHT_LAYERS") || k.Contains("RENDERING_LAYERS")) return "Rendering layers";
            if (k.Contains("INSTANCING")) return "Instancing / DOTS";
            if (k.Contains("LOD_FADE")) return "LOD crossfade";
            if (k.Contains("FOG")) return "Fog";
            if (k.Contains("DBUFFER") || k.Contains("DECAL")) return "Decals";
            return "Other: " + k;
        }
        static void Increment(Dictionary<string, VariantCount> map, List<VariantCount> list, string name)
        {
            if (!map.TryGetValue(name, out var c)) { c = new VariantCount { name = name }; map.Add(name, c); list.Add(c); }
            c.on++;
        }
        internal static void Record(string shader, string pass, string stage, IList<ShaderCompilerData> data, bool late)
        {
            if (!active || data == null) return;
            foreach (var d in data)
            {
                string platform = d.shaderCompilerPlatform.ToString();
                string key = shader + "\u001f" + pass + "\u001f" + stage + "\u001f" + platform;
                if (!buckets.TryGetValue(key, out var b))
                {
                    b = new VariantBucket { shader = shader, pass = pass, stage = stage, platform = platform };
                    buckets.Add(key, b); report.rows.Add(b);
                }
                if (!late) { b.early++; continue; }
                b.late++;
                var names = new HashSet<string>();
                var families = new HashSet<string>();
                foreach (var k in d.shaderKeywordSet.GetShaderKeywords())
                {
                    string n = k.name;
                    if (string.IsNullOrEmpty(n) || !names.Add(n)) continue;
                    Increment(b.keywordMap, b.keywords, n);
                    families.Add(Family(n));
                }
                foreach (var f in families) Increment(b.familyMap, b.families, f);
            }
        }
    }
    internal sealed class VariantBuildLifecycle : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder => int.MinValue;
        public void OnPreprocessBuild(BuildReport report) => VariantCapture.Begin(report);
        public void OnPostprocessBuild(BuildReport report) => VariantCapture.End(report);
    }
    internal sealed class VariantEarly : IPreprocessShaders, IPreprocessComputeShaders
    {
        public int callbackOrder => int.MinValue;
        public void OnProcessShader(Shader s, ShaderSnippetData p, IList<ShaderCompilerData> d) => VariantCapture.Record(s.name, p.passName + " [" + p.passType + "]", p.shaderType.ToString(), d, false);
        public void OnProcessComputeShader(ComputeShader s, string kernel, IList<ShaderCompilerData> d) => VariantCapture.Record(s.name, kernel, "Compute", d, false);
    }
    internal sealed class VariantLate : IPreprocessShaders, IPreprocessComputeShaders
    {
        public int callbackOrder => int.MaxValue;
        public void OnProcessShader(Shader s, ShaderSnippetData p, IList<ShaderCompilerData> d) => VariantCapture.Record(s.name, p.passName + " [" + p.passType + "]", p.shaderType.ToString(), d, true);
        public void OnProcessComputeShader(ComputeShader s, string kernel, IList<ShaderCompilerData> d) => VariantCapture.Record(s.name, kernel, "Compute", d, true);
    }
    public sealed class KoiAIShaderVariantAnalyzer : EditorWindow
    {
        VariantReport report;
        Vector2 scroll;
        string search = "";
        int tab, limit = 50;
        bool fragmentOnly;
        [MenuItem("Tools/Koi AI/Shader Variant Analyzer")]
        static void Open() => GetWindow<KoiAIShaderVariantAnalyzer>("Shader Variant Analyzer");
        void OnEnable() => Reload();
        void Reload()
        {
            try { report = File.Exists(VariantCapture.PathName) ? JsonUtility.FromJson<VariantReport>(File.ReadAllText(VariantCapture.PathName)) : null; }
            catch (Exception ex) { Debug.LogWarning(ex.Message); report = null; }
            Repaint();
        }
        void OnGUI()
        {
            EditorGUILayout.LabelField("Shader Variant Analyzer", EditorStyles.boldLabel);
            bool enabled = EditorPrefs.GetBool(VariantCapture.EnabledKey, false);
            bool next = EditorGUILayout.ToggleLeft("Capture next Player builds (read-only)", enabled);
            if (next != enabled) EditorPrefs.SetBool(VariantCapture.EnabledKey, next);
            EditorGUILayout.HelpBox("Enable capture, build the Windows Player normally, then Reload. Counts are compiler callback entries, not compile time or unique binaries. Earlier engine filtering and separate bundle builds are not measured.", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reload last report")) Reload();
                using (new EditorGUI.DisabledScope(report == null))
                    if (GUILayout.Button("Export CSV")) Export();
            }
            if (report == null) { EditorGUILayout.LabelField("No report yet."); return; }
            EditorGUILayout.LabelField(report.target + " | " + report.date + " | " + report.status);
            EditorGUILayout.LabelField($"All entries: early {report.rows.Sum(x => x.early):N0} / late {report.rows.Sum(x => x.late):N0}");
            search = EditorGUILayout.TextField("Shader / pass filter", search);
            fragmentOnly = EditorGUILayout.Toggle("Fragment only", fragmentOnly);
            tab = GUILayout.Toolbar(tab, new[] { "Shaders", "Pass / Stage / API", "Keywords", "Feature groups" });
            limit = EditorGUILayout.IntSlider("Rows", limit, 10, 250);
            var rows = report.rows.Where(x => (!fragmentOnly || x.stage == "Fragment") && (x.shader + " " + x.pass + " " + x.stage + " " + x.platform).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            long total = rows.Sum(x => x.late);
            EditorGUILayout.LabelField($"Filtered late entries: {total:N0}", EditorStyles.boldLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (tab <= 1)
            {
                var groups = rows.GroupBy(x => tab == 0 ? x.shader : x.shader + " | " + x.pass + " | " + x.stage + " | " + x.platform)
                    .Select(g => new { name = g.Key, early = g.Sum(x => x.early), late = g.Sum(x => x.late) }).OrderByDescending(x => x.late);
                foreach (var g in groups.Take(limit)) Draw(g.name, g.late, total, $"Early {g.early:N0} | Delta {g.early - g.late:N0}");
            }
            else
            {
                EditorGUILayout.HelpBox("Ranked by variable-state score: sum of min(on, off) within each shader/pass/stage/API bucket. Always-on keywords score zero. This is a heuristic, not a measured saving. Groups overlap; do not add their scores.", MessageType.Info);
                var counts = rows.SelectMany(b => (tab == 2 ? b.keywords : b.families).Select(k => new { k.name, k.on, score = Math.Min(k.on, Math.Max(0, b.late - k.on)) }))
                    .GroupBy(k => k.name).Select(g => new { name = g.Key, on = g.Sum(k => k.on), score = g.Sum(k => k.score) }).OrderByDescending(k => k.score).ThenByDescending(k => k.on);
                foreach (var k in counts.Take(limit)) Draw(k.name, k.on, total, $"Variation score {k.score:N0}");
            }
            EditorGUILayout.EndScrollView();
        }
        static void Draw(string name, long count, long total, string detail)
        {
            EditorGUILayout.LabelField(name, EditorStyles.wordWrappedLabel);
            float fraction = total > 0 ? (float)((double)count / total) : 0;
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(false, 18), Mathf.Clamp01(fraction), $"{count:N0} ({fraction:P1}) | {detail}");
            GUILayout.Space(3);
        }
        static string Q(string x) => "\"" + (x ?? "").Replace("\"", "\"\"") + "\"";
        void Export()
        {
            string path = EditorUtility.SaveFilePanel("Export shader report", "", "KoiAIShaderVariants.csv", "csv");
            if (string.IsNullOrEmpty(path)) return;
            var sb = new StringBuilder("Shader,Pass,Stage,API,Early,Late,Type,Name,On,Off,VariationScore\n");
            foreach (var b in report.rows)
            {
                string prefix = string.Join(",", Q(b.shader), Q(b.pass), Q(b.stage), Q(b.platform), b.early.ToString(), b.late.ToString());
                sb.AppendLine(prefix + ",Bucket,,,,");
                foreach (var pair in new[] { new { type = "Keyword", list = b.keywords }, new { type = "Family", list = b.families } })
                    foreach (var k in pair.list)
                    {
                        long off = Math.Max(0, b.late - k.on);
                        sb.AppendLine(prefix + "," + pair.type + "," + Q(k.name) + "," + k.on + "," + off + "," + Math.Min(k.on, off));
                    }
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            Debug.Log("[KoiAI Shader Analyzer] CSV: " + path);
        }
    }
}
