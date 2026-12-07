using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

public static class GameLocalization
{
    public const string PreferenceKey = "core9.language";
    public const string English = "en";
    public const string Korean = "ko";
    public const string Collection = "Core9 UI";

    private static Core9StringTables _tables;
    private static StringTable _additionalTable;
    private static string _language;
    private static bool _localesReady;
    public static event Action Changed;

    public static string Language => _language ??= PlayerPrefs.GetString(PreferenceKey, English);

    public static IReadOnlyList<Locale> Locales => _localesReady
        ? LocalizationSettings.AvailableLocales.Locales
        : Array.Empty<Locale>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Changed = null;
        _language = null;
        _tables = null;
        _additionalTable = null;
        _localesReady = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        var initialization = LocalizationSettings.InitializationOperation;
        initialization.Completed += operation =>
        {
            if (operation.Status != AsyncOperationStatus.Succeeded)
                return;

            _localesReady = true;
            Locale locale = FindLocale(Language);
            if (locale == null)
            {
                _language = English;
                locale = FindLocale(English);
            }

            ApplyUnityLocale(locale);
            Changed?.Invoke();
        };
    }

    public static void Select(string language)
    {
        if (language == Language)
            return;

        Locale locale = FindLocale(language);
        if (locale == null)
            return;

        _language = language;
        PlayerPrefs.SetString(PreferenceKey, language);
        PlayerPrefs.Save();

        ApplyUnityLocale(locale);
        Changed?.Invoke();
    }

    private static Locale FindLocale(string code)
    {
        foreach (Locale locale in Locales)
            if (locale.Identifier.Code == code)
                return locale;

        return null;
    }

    private static void ApplyUnityLocale(Locale locale)
    {
        _additionalTable = null;
        if (locale == null)
            return;

        LocalizationSettings.SelectedLocale = locale;
        string code = locale.Identifier.Code;
        if (code == English || code == Korean)
            return;

        var table = LocalizationSettings.StringDatabase.GetTableAsync(Collection, locale);
        if (table.IsDone)
        {
            _additionalTable = table.Result;
            return;
        }

        table.Completed += operation =>
        {
            if (operation.Status != AsyncOperationStatus.Succeeded || operation.Result == null || Language != code)
                return;

            _additionalTable = operation.Result;
            Changed?.Invoke();
        };
    }

    public static string Text(string key, params object[] arguments)
    {
        // A local reference lets the first frame render in the saved language without blocking Addressables.
        if (_tables == null)
            _tables = Resources.Load<Core9StringTables>("Core9 String Tables");

        StringTable localized = Language == Korean ? _tables?.Korean : _additionalTable;
        string value = localized?.GetEntry(key)?.Value;
        if (string.IsNullOrEmpty(value))
            value = _tables?.English?.GetEntry(key)?.Value;
        if (string.IsNullOrEmpty(value))
            return key;

        return arguments.Length == 0 ? value : string.Format(value, arguments);
    }

    public static string Content(string key, string english)
    {
        string value = Text(key);
        return value == key ? english : value;
    }

    public static string Tower(TowerType type, string english = null) =>
        Language == English && english != null
            ? english
            : Content("tower." + type, english ?? type.ToString());

    public static string Stat(TowerStatType type, string english) =>
        Language == English ? english : Content("stat." + type, english);

    public static string UniqueStat(TowerUniqueStatType type) =>
        Language == English ? type.ToString() : Content("stat." + type, type.ToString());

    public static string Pattern(CoreSlotPatternData pattern) =>
        Content("pattern." + pattern.PatternId, pattern.PatternName);

}
