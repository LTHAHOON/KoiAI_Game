using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace KoiAI.EditorTools
{
    public static class TerrarumSansBitmapFontRebuildTool
    {
        private const string SourceFontPath = "Assets/_KoiAI_Project/Assets/Font/TerrarumSansBitmap.otf";
        private const string GlobalKrFontPath = "Assets/_KoiAI_Project/Assets/Font/TerrarumSansBitmap SDF_TMP_Static_GlobalKR.asset";
        private const string EnFontPath = "Assets/_KoiAI_Project/Assets/Font/TerrarumSansBitmap SDF_TMP_Static_EN.asset";

        private const int TargetSamplingPointSize = 17;
        private const int TargetAtlasPadding = 4;
        private const GlyphRenderMode TargetRenderMode = GlyphRenderMode.SDFAA;

        [MenuItem("KoiAI/Rebuild TerrarumSansBitmap TMP Fonts (Fix MSAA Bleeding)")]
        public static void RebuildTerrarumSansBitmapFonts()
        {
            RebuildTerrarumSansBitmapFonts(showDialog: true);
        }

        public static string RebuildTerrarumSansBitmapFonts(bool showDialog)
        {
            ShaderUtilities.GetShaderPropertyIDs();

            Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
            if (sourceFont == null)
            {
                string err = $"[FontRebuildTool] 소스 폰트를 찾을 수 없습니다: {SourceFontPath}";
                Debug.LogError(err);
                return err;
            }

            List<string> summaryLines = new();

            bool krSuccess = RebuildStaticFontAsset(
                sourceFont,
                GlobalKrFontPath,
                TargetSamplingPointSize,
                TargetAtlasPadding,
                TargetRenderMode,
                new[]
                {
                    new Vector2Int(4096, 2048),
                    new Vector2Int(4096, 4096),
                },
                summaryLines);

            bool enSuccess = RebuildStaticFontAsset(
                sourceFont,
                EnFontPath,
                TargetSamplingPointSize,
                TargetAtlasPadding,
                TargetRenderMode,
                new[]
                {
                    new Vector2Int(512, 512),
                    new Vector2Int(1024, 512),
                    new Vector2Int(1024, 1024),
                },
                summaryLines);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = string.Join("\n", summaryLines);
            Debug.Log($"[FontRebuildTool] 완료\n{summary}");

            if (showDialog)
            {
                EditorUtility.DisplayDialog(
                    krSuccess && enSuccess ? "TMP 폰트 재생성 완료" : "TMP 폰트 재생성 결과 확인",
                    summary,
                    "확인");
            }

            return summary;
        }

        private static bool RebuildStaticFontAsset(
            Font sourceFont,
            string fontAssetPath,
            int samplingPointSize,
            int atlasPadding,
            GlyphRenderMode renderMode,
            Vector2Int[] atlasCandidates,
            List<string> summaryLines)
        {
            TMP_FontAsset target = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontAssetPath);
            if (target == null)
            {
                summaryLines.Add($"[실패] 폰트 에셋을 찾을 수 없음: {fontAssetPath}");
                return false;
            }

            Texture2D targetAtlas = target.atlasTexture;
            if (targetAtlas == null)
            {
                summaryLines.Add($"[실패] 기존 Atlas Texture가 없음: {target.name}");
                return false;
            }

            uint[] unicodes = CollectExistingUnicodes(target);
            if (unicodes.Length == 0)
            {
                summaryLines.Add($"[실패] 기존 characterTable이 비어 있음: {target.name}");
                return false;
            }

            TMP_FontAsset generated = null;
            Vector2Int chosenSize = Vector2Int.zero;
            int missingCount = 0;

            try
            {
                for (int i = 0; i < atlasCandidates.Length; i++)
                {
                    Vector2Int candidate = atlasCandidates[i];
                    TMP_FontAsset attempt = TMP_FontAsset.CreateFontAsset(
                        sourceFont,
                        samplingPointSize,
                        atlasPadding,
                        renderMode,
                        candidate.x,
                        candidate.y,
                        AtlasPopulationMode.Dynamic,
                        enableMultiAtlasSupport: false);

                    if (attempt == null)
                    {
                        continue;
                    }

                    bool allAdded = attempt.TryAddCharacters(unicodes, out uint[] missing);
                    int currentMissing = missing != null ? missing.Length : 0;

                    if (allAdded || i == atlasCandidates.Length - 1)
                    {
                        generated = attempt;
                        chosenSize = candidate;
                        missingCount = currentMissing;
                        break;
                    }

                    DestroyTempFontAsset(attempt);
                }

                if (generated == null || generated.atlasTexture == null)
                {
                    summaryLines.Add($"[실패] TMP_FontAsset 생성 실패: {target.name}");
                    return false;
                }

                Texture2D generatedAtlas = generated.atlasTexture;
                generatedAtlas.Apply(false, false);

                string originalAtlasName = targetAtlas.name;
                EditorUtility.CopySerialized(generatedAtlas, targetAtlas);
                targetAtlas.name = originalAtlasName;
                targetAtlas.filterMode = FilterMode.Bilinear;
                targetAtlas.wrapMode = TextureWrapMode.Clamp;
                targetAtlas.Apply(false, true);
                EditorUtility.SetDirty(targetAtlas);

                target.glyphTable.Clear();
                target.glyphTable.AddRange(generated.glyphTable);

                target.characterTable.Clear();
                target.characterTable.AddRange(generated.characterTable);

                target.atlasPopulationMode = AtlasPopulationMode.Static;

                FontAssetCreationSettings settings = target.creationSettings;
                settings.pointSize = samplingPointSize;
                settings.padding = atlasPadding;
                settings.atlasWidth = chosenSize.x;
                settings.atlasHeight = chosenSize.y;
                settings.renderMode = (int)renderMode;
                target.creationSettings = settings;

                SerializedObject targetSo = new(target);
                SetIntProperty(targetSo, "m_AtlasWidth", chosenSize.x);
                SetIntProperty(targetSo, "m_AtlasHeight", chosenSize.y);
                SetIntProperty(targetSo, "m_AtlasPadding", atlasPadding);
                SetIntProperty(targetSo, "m_AtlasRenderMode", (int)renderMode);
                ClearArrayProperty(targetSo, "m_UsedGlyphRects");
                ClearArrayProperty(targetSo, "m_FreeGlyphRects");
                targetSo.ApplyModifiedPropertiesWithoutUndo();

                float gradientScale = atlasPadding + 1f;
                if (target.material != null)
                {
                    UpdateMaterialProperties(target.material, targetAtlas, gradientScale, chosenSize.x, chosenSize.y);
                }

                int syncedPresetCount = SyncMaterialPresets(targetAtlas, gradientScale, chosenSize.x, chosenSize.y);

                target.ReadFontAssetDefinition();
                EditorUtility.SetDirty(target);
                TMPro_EventManager.ON_FONT_PROPERTY_CHANGED(true, target);

                summaryLines.Add(
                    $"[완료] {target.name}: {unicodes.Length - missingCount}/{unicodes.Length}자, " +
                    $"Atlas {chosenSize.x}x{chosenSize.y}, Padding {atlasPadding} (GradientScale {gradientScale}), " +
                    $"동기화된 Preset {syncedPresetCount}개");

                if (missingCount > 0)
                {
                    Debug.LogWarning($"[FontRebuildTool] {target.name}: {missingCount}개 문자가 아틀라스에 포함되지 않았습니다.");
                }

                return true;
            }
            finally
            {
                DestroyTempFontAsset(generated);
            }
        }

        private static uint[] CollectExistingUnicodes(TMP_FontAsset fontAsset)
        {
            List<uint> list = new(fontAsset.characterTable.Count);
            HashSet<uint> seen = new();
            for (int i = 0; i < fontAsset.characterTable.Count; i++)
            {
                uint unicode = fontAsset.characterTable[i].unicode;
                if (seen.Add(unicode))
                {
                    list.Add(unicode);
                }
            }

            list.Sort();
            return list.ToArray();
        }

        private static int SyncMaterialPresets(Texture2D atlasTexture, float gradientScale, int atlasWidth, int atlasHeight)
        {
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/_KoiAI_Project" });
            int count = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string matPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null || !mat.HasProperty(ShaderUtilities.ID_MainTex))
                {
                    continue;
                }

                if (mat.GetTexture(ShaderUtilities.ID_MainTex) != atlasTexture)
                {
                    continue;
                }

                UpdateMaterialProperties(mat, atlasTexture, gradientScale, atlasWidth, atlasHeight);
                count++;
            }

            return count;
        }

        private static void UpdateMaterialProperties(Material mat, Texture2D atlasTexture, float gradientScale, int atlasWidth, int atlasHeight)
        {
            if (mat.HasProperty(ShaderUtilities.ID_MainTex))
            {
                mat.SetTexture(ShaderUtilities.ID_MainTex, atlasTexture);
            }

            if (mat.HasProperty(ShaderUtilities.ID_GradientScale))
            {
                mat.SetFloat(ShaderUtilities.ID_GradientScale, gradientScale);
            }

            if (mat.HasProperty(ShaderUtilities.ID_TextureWidth))
            {
                mat.SetFloat(ShaderUtilities.ID_TextureWidth, atlasWidth);
            }

            if (mat.HasProperty(ShaderUtilities.ID_TextureHeight))
            {
                mat.SetFloat(ShaderUtilities.ID_TextureHeight, atlasHeight);
            }

            EditorUtility.SetDirty(mat);
        }

        private static void SetIntProperty(SerializedObject so, string propertyName, int value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.intValue = value;
            }
        }

        private static void ClearArrayProperty(SerializedObject so, string propertyName)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null && prop.isArray)
            {
                prop.ClearArray();
            }
        }

        private static void DestroyTempFontAsset(TMP_FontAsset temp)
        {
            if (temp == null)
            {
                return;
            }

            if (temp.atlasTextures != null)
            {
                for (int i = 0; i < temp.atlasTextures.Length; i++)
                {
                    if (temp.atlasTextures[i] != null)
                    {
                        UnityEngine.Object.DestroyImmediate(temp.atlasTextures[i]);
                    }
                }
            }

            if (temp.material != null)
            {
                UnityEngine.Object.DestroyImmediate(temp.material);
            }

            UnityEngine.Object.DestroyImmediate(temp);
        }
    }
}
