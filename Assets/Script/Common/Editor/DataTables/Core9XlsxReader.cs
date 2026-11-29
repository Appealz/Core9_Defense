using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using UnityEngine;

namespace Core9.DataTables.Editor
{
    public static class Core9XlsxReader
    {
        public const string DescriptionSheetName = "속성설명";

        public static string ProjectDataTablesPath => Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "DataTables"));

        public static DataTableSet ReadProjectDataTables() => ReadDirectory(ProjectDataTablesPath);

        public static DataTableSet ReadDirectory(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                throw new ArgumentException("DataTables directory is empty.", nameof(directoryPath));

            string fullPath = Path.GetFullPath(directoryPath);

            if (!Directory.Exists(fullPath))
                throw new DirectoryNotFoundException($"DataTables directory was not found: {fullPath}");

            var workbooks = new Dictionary<string, DataTableWorkbook>(StringComparer.Ordinal);

            foreach (string path in Directory.GetFiles(fullPath, "*.xlsx", SearchOption.TopDirectoryOnly)
                         .Where(path => !Path.GetFileName(path).StartsWith("~$", StringComparison.Ordinal))
                         .OrderBy(path => path, StringComparer.Ordinal))
            {
                DataTableWorkbook workbook = ReadWorkbook(path);

                if (!workbooks.TryAdd(workbook.FileName, workbook))
                    throw new InvalidDataException($"Duplicate workbook name: {workbook.FileName}");
            }

            return new DataTableSet(fullPath, workbooks);
        }

        public static DataTableWorkbook ReadWorkbook(string workbookPath)
        {
            string fullPath = Path.GetFullPath(workbookPath);

            using FileStream stream = File.Open(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            XDocument workbookDocument = LoadXml(archive, "xl/workbook.xml");
            XDocument relationshipsDocument = LoadXml(archive, "xl/_rels/workbook.xml.rels");
            List<string> sharedStrings = ReadSharedStrings(archive);
            Dictionary<string, string> relationshipTargets = relationshipsDocument
                .Descendants()
                .Where(element => element.Name.LocalName == "Relationship")
                .ToDictionary(
                    element => (string)element.Attribute("Id"),
                    element => NormalizeArchivePath("xl", (string)element.Attribute("Target")),
                    StringComparer.Ordinal);
            var sheets = new Dictionary<string, DataTableSheet>(StringComparer.Ordinal);

            foreach (XElement sheetElement in workbookDocument.Descendants()
                         .Where(element => element.Name.LocalName == "sheet"))
            {
                string sheetName = (string)sheetElement.Attribute("name") ?? string.Empty;

                if (string.Equals(sheetName, DescriptionSheetName, StringComparison.Ordinal))
                    continue;

                XAttribute relationshipAttribute = sheetElement.Attributes()
                    .FirstOrDefault(attribute => attribute.Name.LocalName == "id");

                if (relationshipAttribute == null ||
                    !relationshipTargets.TryGetValue(relationshipAttribute.Value, out string sheetPath))
                {
                    throw new InvalidDataException($"Worksheet relationship is missing: {sheetName}");
                }

                DataTableSheet sheet = ReadSheet(archive, sheetPath, sheetName, sharedStrings);

                if (!sheets.TryAdd(sheetName, sheet))
                    throw new InvalidDataException($"Duplicate worksheet name: {sheetName}");
            }

            return new DataTableWorkbook(Path.GetFileName(fullPath), fullPath, sheets);
        }

        private static DataTableSheet ReadSheet(
            ZipArchive archive,
            string sheetPath,
            string sheetName,
            IReadOnlyList<string> sharedStrings)
        {
            XDocument document = LoadXml(archive, sheetPath);
            List<XElement> rowElements = document.Descendants()
                .Where(element => element.Name.LocalName == "row")
                .ToList();

            if (rowElements.Count == 0)
                return new DataTableSheet(sheetName, Array.Empty<string>(), new List<DataTableRow>());

            XElement headerRowElement = rowElements[0];
            Dictionary<int, DataTableCell> headerCells = ReadCells(headerRowElement, sharedStrings);
            int maximumHeaderColumn = headerCells.Count == 0 ? -1 : headerCells.Keys.Max();
            var headers = new List<string>();

            for (int columnIndex = 0; columnIndex <= maximumHeaderColumn; columnIndex++)
                headers.Add(headerCells.TryGetValue(columnIndex, out DataTableCell cell) ? cell.RawValue : string.Empty);

            var rows = new List<DataTableRow>();

            for (int rowIndex = 1; rowIndex < rowElements.Count; rowIndex++)
            {
                XElement rowElement = rowElements[rowIndex];
                Dictionary<int, DataTableCell> sourceCells = ReadCells(rowElement, sharedStrings);

                if (sourceCells.Values.All(cell => cell.IsBlank))
                    continue;

                var cells = new Dictionary<string, DataTableCell>(StringComparer.Ordinal);

                for (int columnIndex = 0; columnIndex < headers.Count; columnIndex++)
                {
                    string header = headers[columnIndex];

                    if (string.IsNullOrWhiteSpace(header))
                        continue;

                    if (!sourceCells.TryGetValue(columnIndex, out DataTableCell cell))
                        cell = new DataTableCell(string.Empty, string.Empty, string.Empty, DataTableCellKind.Blank);

                    cells[header] = cell;
                }

                int excelRowNumber = int.TryParse(
                    (string)rowElement.Attribute("r"),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int parsedRowNumber)
                    ? parsedRowNumber
                    : rowIndex + 1;
                rows.Add(new DataTableRow(excelRowNumber, cells));
            }

            return new DataTableSheet(sheetName, headers, rows);
        }

        private static Dictionary<int, DataTableCell> ReadCells(
            XElement rowElement,
            IReadOnlyList<string> sharedStrings)
        {
            var result = new Dictionary<int, DataTableCell>();

            foreach (XElement cellElement in rowElement.Elements()
                         .Where(element => element.Name.LocalName == "c"))
            {
                string address = (string)cellElement.Attribute("r") ?? string.Empty;
                int columnIndex = GetColumnIndex(address);
                string type = (string)cellElement.Attribute("t") ?? string.Empty;
                string formula = cellElement.Elements()
                    .FirstOrDefault(element => element.Name.LocalName == "f")?.Value ?? string.Empty;
                string rawValue = ReadCellValue(cellElement, type, sharedStrings);
                DataTableCellKind kind = GetCellKind(type, formula, rawValue);
                result[columnIndex] = new DataTableCell(address, rawValue, formula, kind);
            }

            return result;
        }

        private static string ReadCellValue(
            XElement cellElement,
            string type,
            IReadOnlyList<string> sharedStrings)
        {
            if (string.Equals(type, "inlineStr", StringComparison.Ordinal))
            {
                return string.Concat(cellElement.Descendants()
                    .Where(element => element.Name.LocalName == "t")
                    .Select(element => element.Value));
            }

            string value = cellElement.Elements()
                .FirstOrDefault(element => element.Name.LocalName == "v")?.Value ?? string.Empty;

            if (string.Equals(type, "s", StringComparison.Ordinal) &&
                int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sharedStringIndex) &&
                sharedStringIndex >= 0 && sharedStringIndex < sharedStrings.Count)
            {
                return sharedStrings[sharedStringIndex];
            }

            if (string.Equals(type, "b", StringComparison.Ordinal))
                return value == "1" ? bool.TrueString : bool.FalseString;

            return value;
        }

        private static DataTableCellKind GetCellKind(string type, string formula, string rawValue)
        {
            if (!string.IsNullOrWhiteSpace(formula))
                return DataTableCellKind.Formula;
            if (string.IsNullOrWhiteSpace(rawValue))
                return DataTableCellKind.Blank;

            return type switch
            {
                "b" => DataTableCellKind.Boolean,
                "e" => DataTableCellKind.Error,
                "s" => DataTableCellKind.String,
                "str" => DataTableCellKind.String,
                "inlineStr" => DataTableCellKind.String,
                _ => DataTableCellKind.Number
            };
        }

        private static List<string> ReadSharedStrings(ZipArchive archive)
        {
            ZipArchiveEntry entry = archive.GetEntry("xl/sharedStrings.xml");

            if (entry == null)
                return new List<string>();

            using Stream stream = entry.Open();
            XDocument document = XDocument.Load(stream, LoadOptions.None);
            return document.Descendants()
                .Where(element => element.Name.LocalName == "si")
                .Select(item => string.Concat(item.Descendants()
                    .Where(element => element.Name.LocalName == "t")
                    .Select(element => element.Value)))
                .ToList();
        }

        private static XDocument LoadXml(ZipArchive archive, string entryPath)
        {
            ZipArchiveEntry entry = archive.GetEntry(entryPath);

            if (entry == null)
                throw new InvalidDataException($"Required XLSX part is missing: {entryPath}");

            using Stream stream = entry.Open();
            return XDocument.Load(stream, LoadOptions.None);
        }

        private static string NormalizeArchivePath(string baseDirectory, string target)
        {
            string candidate = string.IsNullOrEmpty(target) ? string.Empty : target.Replace('\\', '/');

            if (candidate.StartsWith("/", StringComparison.Ordinal))
                candidate = candidate.TrimStart('/');
            else if (!candidate.StartsWith("xl/", StringComparison.Ordinal))
                candidate = baseDirectory.TrimEnd('/') + "/" + candidate;

            var segments = new List<string>();

            foreach (string segment in candidate.Split('/'))
            {
                if (string.IsNullOrEmpty(segment) || segment == ".")
                    continue;
                if (segment == "..")
                {
                    if (segments.Count > 0)
                        segments.RemoveAt(segments.Count - 1);
                    continue;
                }

                segments.Add(segment);
            }

            return string.Join("/", segments);
        }

        private static int GetColumnIndex(string address)
        {
            int index = 0;
            int letterCount = 0;

            while (letterCount < address.Length && char.IsLetter(address[letterCount]))
            {
                index = index * 26 + (char.ToUpperInvariant(address[letterCount]) - 'A' + 1);
                letterCount++;
            }

            return Math.Max(0, index - 1);
        }
    }
}
