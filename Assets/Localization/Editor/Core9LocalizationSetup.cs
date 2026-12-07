using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.TextCore.LowLevel;

public static class Core9LocalizationSetup
{
    private const string Root = "Assets/Localization";
    private const string Tables = Root + "/Tables";
    private const string TableReferencesPath = Root + "/Resources/Core9 String Tables.asset";
    private const string FontPath = Root + "/NotoSansKR-Regular SDF.asset";

    [MenuItem("Tools/Core9/Sync Localization")]
    public static void Sync()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before syncing localization.");

        var rows = File.ReadLines(Root + "/Core9Strings.tsv")
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.Split('\t').Select(value => value.Replace("\\n", "\n")).ToArray())
            .ToDictionary(row => row[0], row => (English: row[1], Korean: row[2]));

        var english = GetLocale("en");
        var korean = GetLocale("ko");
        if (korean.Metadata.GetMetadata<FallbackLocale>() == null)
        {
            korean.Metadata.AddMetadata(new FallbackLocale { Locale = english });
            EditorUtility.SetDirty(korean);
        }
        var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            AssetDatabase.CreateAsset(settings, Root + "/Localization Settings.asset");
            LocalizationEditorSettings.ActiveLocalizationSettings = settings;
        }
        if (!settings.GetStartupLocaleSelectors().Any())
        {
            settings.GetStartupLocaleSelectors().Add(new SpecificLocaleSelector { LocaleId = english.Identifier });
            EditorUtility.SetDirty(settings);
        }

        var collection = LocalizationEditorSettings.GetStringTableCollection(GameLocalization.Collection)
            ?? LocalizationEditorSettings.CreateStringTableCollection(
                GameLocalization.Collection, Tables, new[] { english, korean });
        var englishTable = (StringTable)collection.GetTable(english.Identifier);
        var koreanTable = (StringTable)collection.GetTable(korean.Identifier);
        foreach (var (key, value) in rows)
        {
            englishTable.AddEntry(key, value.English);
            koreanTable.AddEntry(key, value.Korean);
        }
        EditorUtility.SetDirty(collection.SharedData);
        EditorUtility.SetDirty(englishTable);
        EditorUtility.SetDirty(koreanTable);
        SetRuntimeTableReferences(englishTable, koreanTable);

        var addressables = AddressableAssetSettingsDefaultObject.Settings;
        addressables.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer;
        EditorUtility.SetDirty(addressables);

        ConfigureFont(rows.Values.SelectMany(row => row.Korean));

        var lookup = rows.Where(row => row.Key.StartsWith("label.", StringComparison.Ordinal) && row.Key != "label.brand")
            .ToDictionary(row => row.Value.English, row => row.Key);
        int count = BindScene("Assets/Scenes/Lobby.unity", lookup);
        count += BindScene("Assets/Scenes/Battle.unity", lookup);
        count += BindPrefab("Assets/Prefabs/FlyingGem.prefab", lookup);
        AssetDatabase.SaveAssets();
        Debug.Log($"Core9 localization: {rows.Count} keys per locale, {count} new static label bindings.");
    }

    private static void SetRuntimeTableReferences(StringTable english, StringTable korean)
    {
        var tables = AssetDatabase.LoadAssetAtPath<Core9StringTables>(TableReferencesPath);
        if (tables == null)
        {
            tables = ScriptableObject.CreateInstance<Core9StringTables>();
            AssetDatabase.CreateAsset(tables, TableReferencesPath);
        }

        var serialized = new SerializedObject(tables);
        serialized.FindProperty("_english").objectReferenceValue = english;
        serialized.FindProperty("_korean").objectReferenceValue = korean;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Locale GetLocale(string code)
    {
        var locale = LocalizationEditorSettings.GetLocale(code);
        if (locale != null)
            return locale;

        locale = Locale.CreateLocale(code);
        AssetDatabase.CreateAsset(locale, $"{Root}/{code}.asset");
        LocalizationEditorSettings.AddLocale(locale);
        return locale;
    }

    private static void ConfigureFont(IEnumerable<char> characters)
    {
        var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (asset == null)
        {
            var source = AssetDatabase.LoadAssetAtPath<Font>(Root + "/NotoSansKR-Regular.otf");
            asset = TMP_FontAsset.CreateFontAsset(source, 60, 6, GlyphRenderMode.SDFAA, 2048, 2048);
            if (asset == null)
                throw new InvalidOperationException("Noto Sans KR could not be loaded by TextCore.");
            asset.name = "NotoSansKR-Regular SDF";
            asset.atlasTexture.name = "NotoSansKR Atlas";
            asset.material.name = "NotoSansKR Material";
            AssetDatabase.CreateAsset(asset, FontPath);
            AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
            AssetDatabase.AddObjectToAsset(asset.material, asset);
        }

        string hangul = new string(characters.Where(c => c >= '\uAC00' && c <= '\uD7A3')
            .Distinct().Where(c => !asset.HasCharacter(c)).ToArray());
        if (hangul.Length > 0 && !asset.TryAddCharacters(hangul, out string missing))
            throw new InvalidOperationException($"Missing Korean glyphs: {missing}");

        var font = new SerializedObject(asset);
        font.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
        font.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);

        var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset");
        var serialized = new SerializedObject(settings);
        var fallbacks = serialized.FindProperty("m_fallbackFontAssets");
        for (int i = 0; i < fallbacks.arraySize; i++)
            if (fallbacks.GetArrayElementAtIndex(i).objectReferenceValue == asset)
                return;

        int index = fallbacks.arraySize;
        fallbacks.InsertArrayElementAtIndex(index);
        fallbacks.GetArrayElementAtIndex(index).objectReferenceValue = asset;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static int BindScene(string path, Dictionary<string, string> lookup)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
        if (scene.isLoaded && scene.isDirty)
            throw new InvalidOperationException($"Save pending edits in {path} before syncing labels.");

        bool opened = !scene.isLoaded;
        if (opened)
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

        try
        {
            int count = Bind(scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TMP_Text>(true)), lookup);
            if (count > 0)
                EditorSceneManager.SaveScene(scene);
            return count;
        }
        finally
        {
            if (opened)
                EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static int BindPrefab(string path, Dictionary<string, string> lookup)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            int count = Bind(root.GetComponentsInChildren<TMP_Text>(true), lookup);
            if (count > 0)
                PrefabUtility.SaveAsPrefabAsset(root, path);
            return count;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static int Bind(IEnumerable<TMP_Text> labels, Dictionary<string, string> lookup)
    {
        int added = 0;
        foreach (var label in labels)
        {
            if (label.GetComponent<LocalizedLabel>() != null || !lookup.TryGetValue(label.text, out string key))
                continue;

            var binding = new SerializedObject(label.gameObject.AddComponent<LocalizedLabel>());
            binding.FindProperty("_key").stringValue = key;
            binding.ApplyModifiedPropertiesWithoutUndo();
            added++;
        }
        return added;
    }
}
