using System;
using System.Collections.Generic;

namespace Core9.DataTables.Editor
{
    public static class Core9DataTableService
    {
        public static DataTableReport ValidateProjectDataTables()
        {
            var report = new DataTableReport();

            try
            {
                DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
                report.Issues.AddRange(Core9DataTableValidator.Validate(data));

                if (!report.HasErrors)
                    Core9DataTableDiffEngine.AppendDiff(data, report);
            }
            catch (Exception exception)
            {
                report.Issues.Add(new DataTableIssue(
                    DataTableIssueSeverity.Error,
                    "Reader",
                    string.Empty,
                    string.Empty,
                    exception.Message));
            }

            return report;
        }

        public static DataTableReport PreviewProjectDiff()
        {
            var report = new DataTableReport();

            try
            {
                DataTableSet data = Core9XlsxReader.ReadProjectDataTables();
                report.Issues.AddRange(Core9DataTableValidator.Validate(data));

                if (!report.HasErrors)
                    Core9DataTableDiffEngine.AppendDiff(data, report);
            }
            catch (Exception exception)
            {
                report.Issues.Add(new DataTableIssue(
                    DataTableIssueSeverity.Error,
                    "Preview",
                    string.Empty,
                    string.Empty,
                    exception.ToString()));
            }

            return report;
        }

        public static DataTableReport PreviewDiff(DataTableSet data)
        {
            GameStartData startData = UnityEditor.AssetDatabase.LoadAssetAtPath<GameStartData>(
                Core9DataTableDiffEngine.GameStartDataPath);
            return PreviewDiff(data, startData);
        }

        public static DataTableReport PreviewDiff(DataTableSet data, GameStartData startData)
        {
            return PreviewDiff(data, startData, null);
        }

        internal static DataTableReport PreviewDiff(
            DataTableSet data,
            GameStartData startData,
            IReadOnlyDictionary<string, CoreSlotEffectDefinition> slotEffects)
        {
            var report = new DataTableReport();
            report.Issues.AddRange(Core9DataTableValidator.Validate(data));

            if (!report.HasErrors)
                Core9DataTableDiffEngine.AppendDiff(data, report, startData, slotEffects);

            return report;
        }
    }
}
