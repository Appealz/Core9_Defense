using System;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace Core9.DataTables.Editor
{
    internal sealed class Core9SerializedApplyOperation
    {
        private Core9SerializedApplyOperation(
            string table,
            string dataId,
            string propertyName,
            UnityEngine.Object target,
            string propertyPath,
            string currentValue,
            string excelValue,
            SerializedPropertyType propertyType,
            object parsedValue)
        {
            Table = table;
            DataId = dataId;
            PropertyName = propertyName;
            Target = target;
            PropertyPath = propertyPath;
            CurrentValue = currentValue;
            ExcelValue = excelValue;
            PropertyType = propertyType;
            ParsedValue = parsedValue;
        }

        public string Table { get; }
        public string DataId { get; }
        public string PropertyName { get; }
        public UnityEngine.Object Target { get; }
        public string PropertyPath { get; }
        public string CurrentValue { get; }
        public string ExcelValue { get; }
        private SerializedPropertyType PropertyType { get; }
        private object ParsedValue { get; }

        public static bool TryCreate(
            string table,
            string dataId,
            string propertyName,
            UnityEngine.Object target,
            string propertyPath,
            SerializedProperty property,
            string excelValue,
            out Core9SerializedApplyOperation operation,
            out string error)
        {
            operation = null;
            error = null;
            string currentValue = GetValue(property);

            if (!TryParse(property, excelValue, out object parsedValue, out string normalizedValue, out error))
                return false;

            if (Core9DataTableDiffEngine.ValuesEqual(currentValue, normalizedValue))
                return true;

            operation = new Core9SerializedApplyOperation(
                table,
                dataId,
                propertyName,
                target,
                propertyPath,
                currentValue,
                normalizedValue,
                property.propertyType,
                parsedValue);
            return true;
        }

        public void SetValue(SerializedProperty property)
        {
            if (property.propertyType != PropertyType)
                throw new InvalidOperationException($"Serialized property type changed: {PropertyPath}");

            switch (PropertyType)
            {
                case SerializedPropertyType.Integer:
                    property.intValue = (int)ParsedValue;
                    break;
                case SerializedPropertyType.Float:
                    property.floatValue = (float)ParsedValue;
                    break;
                case SerializedPropertyType.Boolean:
                    property.boolValue = (bool)ParsedValue;
                    break;
                case SerializedPropertyType.Enum:
                    property.enumValueIndex = (int)ParsedValue;
                    break;
                case SerializedPropertyType.String:
                    property.stringValue = (string)ParsedValue;
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported serialized property type: {PropertyType}");
            }
        }

        public DataTableDiffEntry ToDiffEntry() =>
            new(
                Table,
                DataId,
                PropertyName,
                CurrentValue,
                ExcelValue,
                true,
                DataTableIssueSeverity.Info,
                AssetDatabase.GetAssetPath(Target));

        public static string GetValue(SerializedProperty property)
        {
            return property.propertyType switch
            {
                SerializedPropertyType.Integer => property.intValue.ToString(CultureInfo.InvariantCulture),
                SerializedPropertyType.Float => property.floatValue.ToString("R", CultureInfo.InvariantCulture),
                SerializedPropertyType.Boolean => property.boolValue ? bool.TrueString : bool.FalseString,
                SerializedPropertyType.Enum => property.enumValueIndex >= 0 && property.enumValueIndex < property.enumNames.Length
                    ? property.enumNames[property.enumValueIndex]
                    : property.enumValueIndex.ToString(CultureInfo.InvariantCulture),
                SerializedPropertyType.String => property.stringValue ?? string.Empty,
                _ => string.Empty
            };
        }

        private static bool TryParse(
            SerializedProperty property,
            string rawValue,
            out object parsedValue,
            out string normalizedValue,
            out string error)
        {
            parsedValue = null;
            normalizedValue = string.Empty;
            error = null;

            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer:
                    if (int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer))
                    {
                        parsedValue = integer;
                        normalizedValue = integer.ToString(CultureInfo.InvariantCulture);
                        return true;
                    }
                    break;
                case SerializedPropertyType.Float:
                    if (float.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out float single) &&
                        !float.IsNaN(single) && !float.IsInfinity(single))
                    {
                        parsedValue = single;
                        normalizedValue = single.ToString("R", CultureInfo.InvariantCulture);
                        return true;
                    }
                    break;
                case SerializedPropertyType.Boolean:
                    if (bool.TryParse(rawValue, out bool boolean))
                    {
                        parsedValue = boolean;
                        normalizedValue = boolean ? bool.TrueString : bool.FalseString;
                        return true;
                    }
                    break;
                case SerializedPropertyType.Enum:
                    int enumIndex = Array.IndexOf(property.enumNames, rawValue);

                    if (enumIndex >= 0)
                    {
                        parsedValue = enumIndex;
                        normalizedValue = rawValue;
                        return true;
                    }
                    break;
                case SerializedPropertyType.String:
                    parsedValue = rawValue ?? string.Empty;
                    normalizedValue = rawValue ?? string.Empty;
                    return true;
                default:
                    error = $"Serialized property type is not supported for Apply: {property.propertyType}";
                    return false;
            }

            error = $"Value '{rawValue}' cannot be applied to {property.propertyType}.";
            return false;
        }
    }
}
