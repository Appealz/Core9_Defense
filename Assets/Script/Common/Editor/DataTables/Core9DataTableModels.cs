using System;
using System.Collections.Generic;

namespace Core9.DataTables.Editor
{
    public enum DataTableCellKind
    {
        Blank,
        String,
        Number,
        Boolean,
        Formula,
        Error
    }

    public sealed class DataTableCell
    {
        public DataTableCell(string address, string rawValue, string formula, DataTableCellKind kind)
        {
            Address = address ?? string.Empty;
            RawValue = rawValue ?? string.Empty;
            Formula = formula ?? string.Empty;
            Kind = kind;
        }

        public string Address { get; }
        public string RawValue { get; set; }
        public string Formula { get; set; }
        public DataTableCellKind Kind { get; set; }
        public bool IsBlank => string.IsNullOrWhiteSpace(RawValue) && string.IsNullOrWhiteSpace(Formula);
        public bool IsFormula => !string.IsNullOrWhiteSpace(Formula) || Kind == DataTableCellKind.Formula;
    }

    public sealed class DataTableRow
    {
        private readonly Dictionary<string, DataTableCell> _cells;

        public DataTableRow(int rowNumber, Dictionary<string, DataTableCell> cells)
        {
            RowNumber = rowNumber;
            _cells = cells ?? new Dictionary<string, DataTableCell>(StringComparer.Ordinal);
        }

        public int RowNumber { get; }
        public IReadOnlyDictionary<string, DataTableCell> Cells => _cells;

        public bool TryGetCell(string columnName, out DataTableCell cell) =>
            _cells.TryGetValue(columnName, out cell);

        public DataTableCell GetCell(string columnName)
        {
            _cells.TryGetValue(columnName, out DataTableCell cell);
            return cell;
        }

        public string GetValue(string columnName) => GetCell(columnName)?.RawValue ?? string.Empty;
    }

    public sealed class DataTableSheet
    {
        public DataTableSheet(string name, IReadOnlyList<string> headers, List<DataTableRow> rows)
        {
            Name = name ?? string.Empty;
            Headers = headers ?? Array.Empty<string>();
            Rows = rows ?? new List<DataTableRow>();
        }

        public string Name { get; }
        public IReadOnlyList<string> Headers { get; }
        public List<DataTableRow> Rows { get; }
    }

    public sealed class DataTableWorkbook
    {
        private readonly Dictionary<string, DataTableSheet> _sheets;

        public DataTableWorkbook(string fileName, string fullPath, Dictionary<string, DataTableSheet> sheets)
        {
            FileName = fileName ?? string.Empty;
            FullPath = fullPath ?? string.Empty;
            _sheets = sheets ?? new Dictionary<string, DataTableSheet>(StringComparer.Ordinal);
        }

        public string FileName { get; }
        public string FullPath { get; }
        public IReadOnlyDictionary<string, DataTableSheet> Sheets => _sheets;

        public bool TryGetSheet(string sheetName, out DataTableSheet sheet) =>
            _sheets.TryGetValue(sheetName, out sheet);
    }

    public sealed class DataTableSet
    {
        private readonly Dictionary<string, DataTableWorkbook> _workbooks;

        public DataTableSet(string rootDirectory, Dictionary<string, DataTableWorkbook> workbooks)
        {
            RootDirectory = rootDirectory ?? string.Empty;
            _workbooks = workbooks ?? new Dictionary<string, DataTableWorkbook>(StringComparer.Ordinal);
        }

        public string RootDirectory { get; }
        public IReadOnlyDictionary<string, DataTableWorkbook> Workbooks => _workbooks;

        public bool TryGetWorkbook(string fileName, out DataTableWorkbook workbook) =>
            _workbooks.TryGetValue(fileName, out workbook);

        public bool TryGetSheet(string fileName, string sheetName, out DataTableSheet sheet)
        {
            sheet = null;
            return TryGetWorkbook(fileName, out DataTableWorkbook workbook) &&
                workbook.TryGetSheet(sheetName, out sheet);
        }
    }

    public enum DataTableIssueSeverity
    {
        Info,
        Warning,
        Error
    }

    public sealed class DataTableIssue
    {
        public DataTableIssue(
            DataTableIssueSeverity severity,
            string table,
            string dataId,
            string propertyName,
            string message)
        {
            Severity = severity;
            Table = table ?? string.Empty;
            DataId = dataId ?? string.Empty;
            PropertyName = propertyName ?? string.Empty;
            Message = message ?? string.Empty;
        }

        public DataTableIssueSeverity Severity { get; }
        public string Table { get; }
        public string DataId { get; }
        public string PropertyName { get; }
        public string Message { get; }
    }

    public sealed class DataTableDiffEntry
    {
        public DataTableDiffEntry(
            string table,
            string dataId,
            string propertyName,
            string currentValue,
            string excelValue,
            bool changed,
            DataTableIssueSeverity severity = DataTableIssueSeverity.Info,
            string message = null)
        {
            Table = table ?? string.Empty;
            DataId = dataId ?? string.Empty;
            PropertyName = propertyName ?? string.Empty;
            CurrentValue = currentValue ?? string.Empty;
            ExcelValue = excelValue ?? string.Empty;
            Changed = changed;
            Severity = severity;
            Message = message ?? string.Empty;
        }

        public string Table { get; }
        public string DataId { get; }
        public string PropertyName { get; }
        public string CurrentValue { get; }
        public string ExcelValue { get; }
        public bool Changed { get; }
        public DataTableIssueSeverity Severity { get; }
        public string Message { get; }
    }

    public sealed class DataTableReport
    {
        public List<DataTableIssue> Issues { get; } = new();
        public List<DataTableDiffEntry> Entries { get; } = new();

        public int ErrorCount => Issues.FindAll(issue => issue.Severity == DataTableIssueSeverity.Error).Count;
        public int WarningCount => Issues.FindAll(issue => issue.Severity == DataTableIssueSeverity.Warning).Count;
        public int ChangedCount => Entries.FindAll(entry => entry.Changed).Count;
        public bool HasErrors => ErrorCount > 0;
    }
}
