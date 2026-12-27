using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Condomix.Domain;

public record StatementLine(DateOnly Date, string Description, decimal Amount);

/// <summary>Reads statement CSV files. Banks use different column names and number formats, so both are detected.</summary>
public static class BankStatement
{
    private static readonly string[] DateNames = ["data", "data mov", "data movimento", "data do movimento", "data operacao", "data lancamento", "date"];
    private static readonly string[] DescriptionNames = ["descricao", "descritivo", "descricao do movimento", "description"];
    private static readonly string[] AmountNames = ["valor", "montante", "importancia", "movimento", "amount"];
    private static readonly string[] DateFormats = ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "dd.MM.yyyy"];

    public static IReadOnlyList<StatementLine> Parse(string csv)
    {
        var lines = csv.Replace("\r", "").TrimStart('\uFEFF').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            foreach (var separator in new[] { ';', '\t', ',' })
            {
                var header = Cells(lines[i], separator).Select(Normalize).ToList();
                int date = Find(header, DateNames), text = Find(header, DescriptionNames), amount = Find(header, AmountNames);
                if (date < 0 || text < 0 || amount < 0) continue;
                return ReadRows(lines, i + 1, separator, date, text, amount);
            }
        }
        throw new DomainException("Não encontrei as colunas Data, Descrição e Valor no ficheiro.", "The file does not have the columns Data, Descrição and Valor (date, description and amount).");
    }

    private static List<StatementLine> ReadRows(string[] lines, int first, char separator, int date, int text, int amount)
    {
        var rows = new List<StatementLine>();
        for (var i = first; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            var cells = Cells(lines[i], separator);
            // Banks add totals and notes under the table; those lines have no date.
            if (cells.Count <= Math.Max(date, Math.Max(text, amount)) || cells[date].Trim() == "") continue;
            if (!DateOnly.TryParseExact(cells[date].Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                if (cells[date].Any(char.IsDigit)) throw new DomainException($"Linha {i + 1}: a data \"{cells[date].Trim()}\" não é válida.", $"Line {i + 1}: the date \"{cells[date].Trim()}\" is not valid.");
                continue;
            }
            rows.Add(new StatementLine(day, cells[text].Trim(), ParseAmount(cells[amount], i + 1)));
        }
        return rows;
    }

    public static decimal ParseAmount(string value, int line = 0)
    {
        var text = new string(value.Where(c => !char.IsWhiteSpace(c) && c != '€').ToArray()).Replace("EUR", "");
        int comma = text.LastIndexOf(','), dot = text.LastIndexOf('.');
        // The last separator marks the decimals; the other one groups thousands.
        // "1.234" has no cents, so there the separator can only group thousands.
        if (Regex.IsMatch(text, @"^[+-]?\d{1,3}(\.\d{3})+$|^[+-]?\d{1,3}(,\d{3})+$")) text = text.Replace(".", "").Replace(",", "");
        else text = comma > dot ? text.Replace(".", "").Replace(',', '.') : text.Replace(",", "");
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || decimal.Round(amount, 2) != amount)
            throw new DomainException($"Linha {line}: o valor \"{value.Trim()}\" não é válido.", $"Line {line}: the amount \"{value.Trim()}\" is not valid.");
        return amount;
    }

    private static int Find(List<string> header, string[] names) => header.FindIndex(names.Contains);

    private static string Normalize(string text) => new string(text.Trim().TrimEnd('.').ToLowerInvariant()
        .Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());

    private static List<string> Cells(string line, char separator)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"' && quoted && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
            else if (line[i] == '"') quoted = !quoted;
            else if (line[i] == separator && !quoted) { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(line[i]);
        }
        cells.Add(cell.ToString());
        return cells;
    }
}
