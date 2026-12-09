using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace KoiAI.EditorTools
{
    public sealed class KoiAIMaterialKeywordAnalyzer : EditorWindow
    {
        private sealed class Entry
        {
            public Material Material;
            public string Path, Shader, Keywords, Invalid;
            public bool SceneDependency, Resources, Bundle, Instancing;
        }
        private readonly List<Entry> entries = new();
        private Vector2 scroll;
        private bool litOnly = true, sceneOnly, showMaterials;
        private string search = "";
        private readonly HashSet<string> expanded = new();
        private bool scanned;
        private int total;
        private string status = "Scan Project를 눌러 분석하세요.";

        [MenuItem("Tools/Koi AI/Material Keyword Analyzer")]
        public static void Open() => GetWindow<KoiAIMaterialKeywordAnalyzer>("Material Keywords");

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("Read-only material audit. Groups are material keyword signatures, not compiled shader variants. Scene dependencies are estimates; Addressables and runtime loading require separate verification.", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Scan Project", GUILayout.Height(28))) Scan();
                using (new EditorGUI.DisabledScope(!scanned))
                    if (GUILayout.Button("Export CSV", GUILayout.Height(28))) Export();
            }
            litOnly = EditorGUILayout.ToggleLeft("URP/Lit only", litOnly);
            sceneOnly = EditorGUILayout.ToggleLeft("Enabled build scene dependencies only", sceneOnly);
            showMaterials = EditorGUILayout.ToggleLeft("Expand all groups", showMaterials);
            search = EditorGUILayout.TextField("Filter", search);
            var filtered = Filter().ToList();
            var groups = filtered.GroupBy(Key).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
            EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"Scanned: {total:N0} | Visible: {filtered.Count:N0} | Keyword groups: {groups.Count:N0}", EditorStyles.boldLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Keyword frequency (visible materials)", EditorStyles.boldLabel);
            foreach (var k in filtered.SelectMany(e => e.Keywords.Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries)).GroupBy(x => x).OrderByDescending(g => g.Count()))
                EditorGUILayout.LabelField(k.Key, k.Count().ToString());
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Material keyword groups", EditorStyles.boldLabel);
            foreach (var g in groups)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    var first = g.First();
                    bool open = EditorGUILayout.Foldout(expanded.Contains(g.Key) || showMaterials, $"{first.Shader} — {g.Count()} materials", true);
                    if (!showMaterials) { if (open) expanded.Add(g.Key); else expanded.Remove(g.Key); }
                    EditorGUILayout.LabelField(first.Keywords.Length == 0 ? "(No enabled local keywords)" : first.Keywords, EditorStyles.wordWrappedLabel);
                    if (open)
                        foreach (var e in g)
                        {
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                EditorGUILayout.ObjectField(e.Material, typeof(Material), false);
                                if (GUILayout.Button("Ping", GUILayout.Width(45))) EditorGUIUtility.PingObject(e.Material);
                            }
                            EditorGUILayout.LabelField(e.Path, EditorStyles.miniLabel);
                            EditorGUILayout.LabelField($"Scene: {e.SceneDependency} | Resources: {e.Resources} | Bundle: {e.Bundle} | Instancing: {e.Instancing}", EditorStyles.miniLabel);
                            if (!string.IsNullOrEmpty(e.Invalid)) EditorGUILayout.HelpBox("Stored keywords not declared by shader: " + e.Invalid + " (review only)", MessageType.Warning);
                        }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private IEnumerable<Entry> Filter() => entries.Where(e => (!litOnly || e.Shader == "Universal Render Pipeline/Lit") && (!sceneOnly || e.SceneDependency) && (string.IsNullOrWhiteSpace(search) || (e.Path + " " + e.Shader + " " + e.Keywords + " " + e.Invalid).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0));
        private static string Key(Entry e) => e.Shader + "\n" + e.Keywords;

        private void Scan()
        {
            entries.Clear(); expanded.Clear(); scanned = false; total = 0;
            try
            {
                var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).Where(p => !string.IsNullOrEmpty(p)).ToArray();
                var dependencies = new HashSet<string>(scenes.Length == 0 ? Array.Empty<string>() : AssetDatabase.GetDependencies(scenes, true), StringComparer.Ordinal);
                // Include imported model sub-assets, not only standalone .mat files.
                var paths = AssetDatabase.FindAssets("t:Material", new[]{"Assets"}).Concat(AssetDatabase.FindAssets("t:Model", new[]{"Assets"})).Select(AssetDatabase.GUIDToAssetPath).Distinct().ToArray();
                var seen = new HashSet<int>();
                for (int i = 0; i < paths.Length; i++)
                {
                    var path = paths[i];
                    if (i % 20 == 0 && EditorUtility.DisplayCancelableProgressBar("Material Keyword Analyzer", path, (float)i / Math.Max(1, paths.Length))) { status = "Scan cancelled; results discarded."; entries.Clear(); return; }
                    foreach (var mat in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
                    {
                        if (!seen.Add(mat.GetInstanceID()) || mat.shader == null) continue;
                        var declared = new HashSet<string>(mat.shader.keywordSpace.keywords.Select(k => k.name), StringComparer.Ordinal);
                        var enabled = mat.enabledKeywords.Select(k => k.name).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToArray();
                        var invalid = mat.shaderKeywords.Where(k => !declared.Contains(k)).Distinct().OrderBy(k => k, StringComparer.Ordinal);
                        entries.Add(new Entry { Material = mat, Path = path, Shader = mat.shader.name, Keywords = string.Join(" ", enabled), Invalid = string.Join(" ", invalid), SceneDependency = dependencies.Contains(path), Resources = path.Split('/').Contains("Resources"), Bundle = !string.IsNullOrEmpty(AssetDatabase.GetImplicitAssetBundleName(path)), Instancing = mat.enableInstancing });
                    }
                }
                total = entries.Count; scanned = true;
                status = $"Scan complete. Enabled scenes: {scenes.Length}. Addressables not evaluated.";
            }
            catch (Exception ex) { entries.Clear(); status = "Scan failed: " + ex.Message; Debug.LogException(ex); }
            finally { EditorUtility.ClearProgressBar(); Repaint(); }
        }

        private static string Csv(string value)
        {
            value ??= "";
            if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        private void Export()
        {
            var path = EditorUtility.SaveFilePanel("Export visible materials", "", "KoiAI_MaterialKeywords.csv", "csv");
            if (string.IsNullOrEmpty(path)) return;
            var sb = new StringBuilder("Material,AssetPath,Shader,EnabledKeywords,UndeclaredStoredKeywords,SceneDependency,Resources,AssetBundle,Instancing\r\n");
            foreach (var e in Filter().OrderBy(e => e.Shader).ThenBy(e => e.Keywords).ThenBy(e => e.Path))
                sb.AppendLine(string.Join(",", new[]{e.Material.name,e.Path,e.Shader,e.Keywords,e.Invalid,e.SceneDependency.ToString(),e.Resources.ToString(),e.Bundle.ToString(),e.Instancing.ToString()}.Select(Csv)));
            try { File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true)); status = "CSV exported: " + path; }
            catch (Exception ex) { status = "Export failed: " + ex.Message; Debug.LogException(ex); }
        }
    }
}
