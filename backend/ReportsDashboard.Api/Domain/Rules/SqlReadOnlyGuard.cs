using System.Text;
using System.Text.RegularExpressions;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Domain.Rules;

/// <summary>
/// Validación de solo lectura para lotes T-SQL completos (comentarios, <c>;</c>, <c>SET</c>, <c>DECLARE</c>, tablas temporales,
/// <c>OPENQUERY</c>, CTEs y <c>EXEC</c>). Se rechaza lo que escribe o cambia el servidor fuera de las tablas temporales (<c>#x</c>)
/// y variables de tabla (<c>@x</c>) del propio lote. Es una guía de uso: la barrera real es que la cuenta SQL sea de solo lectura.
/// </summary>
public static partial class SqlReadOnlyGuard
{
    /// <summary>Devuelve la consulta recortada o lanza <see cref="DashboardValidationException"/> con el motivo.</summary>
    public static string Validate(string? text)
    {
        var query = (text ?? "").Trim();
        if (query.Length == 0) throw new DashboardValidationException("Escribí la consulta SQL");
        Assert(query, remote: false);
        return query;
    }

    // EXEC is allowed on purpose so reports can run stored procedures: what a procedure does is up to the account's permissions.
    [GeneratedRegex(@"\b(GRANT|REVOKE|DENY|BACKUP|RESTORE|DBCC|SHUTDOWN|KILL|RECONFIGURE|BULK|USE|WAITFOR|CHECKPOINT|OPENDATASOURCE|(?:ENABLE|DISABLE)\s+TRIGGER)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AlwaysBlocked();

    // Any CREATE/ALTER/DROP not covered by the write targets (views, procedures, logins...) is rejected outright.
    [GeneratedRegex(@"\b(CREATE|ALTER|DROP)\s+(?!TABLE\b|INDEX\b)(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex OtherDdl();

    [GeneratedRegex(@"\b(from|join|apply)\s+(\w+\s*\.\s*){0,3}(b_)?Parameter\b", RegexOptions.IgnoreCase)]
    private static partial Regex ParameterTable();

    [GeneratedRegex(@"\b(OPENQUERY|OPENROWSET)\s*\(([^)]*)\)", RegexOptions.IgnoreCase)]
    private static partial Regex RemoteQuery();

    [GeneratedRegex(@"'§(\d+)'")]
    private static partial Regex StringReference();

    [GeneratedRegex(@"\b(SELECT|WITH|EXEC|EXECUTE)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ReturnsData();

    private static readonly (Regex Pattern, string Verb)[] WriteTargets =
    [
        (new Regex(@"\bINTO\s+([^\s(,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled), "INTO"),
        (new Regex(@"\bUPDATE\s+(?!STATISTICS\b)([^\s(,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled), "UPDATE"),
        (new Regex(@"\bDELETE\s+(?:FROM\s+)?([^\s(,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled), "DELETE"),
        (new Regex(@"\bMERGE\s+(?:INTO\s+)?([^\s(,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled), "MERGE"),
        (new Regex(@"\bTRUNCATE\s+TABLE\s+([^\s(,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled), "TRUNCATE"),
        (new Regex(@"\b(?:CREATE|ALTER)\s+(?:TABLE|INDEX\s+\S+\s+ON)\s+([^\s(,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled), "CREATE/ALTER"),
        (new Regex(@"\bDROP\s+TABLE\s+(?:IF\s+EXISTS\s+)?([^\s(,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled), "DROP"),
    ];

    private static void Assert(string text, bool remote)
    {
        var (code, strings) = Split(text);
        var prefix = remote ? "En la consulta remota: " : "";
        var blocked = AlwaysBlocked().Match(code);
        if (blocked.Success) throw new DashboardValidationException($"{prefix}{blocked.Groups[1].Value.ToUpperInvariant()} no está permitido en un reporte");
        var ddl = OtherDdl().Match(code);
        if (ddl.Success) throw new DashboardValidationException($"{ddl.Groups[1].Value.ToUpperInvariant()} {ddl.Groups[2].Value.ToUpperInvariant()} no está permitido en un reporte");
        foreach (var (pattern, verb) in WriteTargets)
        {
            foreach (Match match in pattern.Matches(code))
            {
                var target = match.Groups[1].Value.Split('.')[^1];
                if (!target.StartsWith('#') && !target.StartsWith('@'))
                    throw new DashboardValidationException($"{prefix}{verb} solo se permite sobre tablas temporales (#tabla) o variables de tabla (@tabla)");
            }
        }
        if (ParameterTable().IsMatch(code))
            throw new DashboardValidationException("La tabla Parameter guarda configuración y credenciales; no se puede consultar desde un reporte");
        // Queries sent to linked servers travel as strings: check them with the same rules.
        foreach (Match match in RemoteQuery().Matches(code))
            foreach (Match reference in StringReference().Matches(match.Groups[2].Value))
                Assert(strings[int.Parse(reference.Groups[1].Value)], remote: true);
        if (!ReturnsData().IsMatch(code))
            throw new DashboardValidationException("La consulta tiene que devolver datos con un SELECT o un EXEC de un procedimiento");
    }

    /// <summary>
    /// Quita los comentarios y separa los literales de texto, para que palabras dentro de datos (<c>'Delete'</c>) o de comentarios
    /// no cuenten. Los nombres entre corchetes pasan a <c>b_nombre</c> (salvo temporales y variables) para que <c>[Delete]</c>
    /// no se lea como la instrucción DELETE.
    /// </summary>
    internal static (string Code, List<string> Strings) Split(string text)
    {
        var code = new StringBuilder(text.Length);
        var strings = new List<string>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            var n = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '-' && n == '-')
            {
                while (i < text.Length && text[i] != '\n') i++;
                code.Append(' ');
                continue;
            }
            if (c == '/' && n == '*')
            {
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 2;
                code.Append(' ');
                continue;
            }
            var previousIsWord = i > 0 && (char.IsLetterOrDigit(text[i - 1]) || text[i - 1] == '_');
            if (c == '\'' || ((c == 'n' || c == 'N') && n == '\'' && !previousIsWord))
            {
                var j = c == '\'' ? i + 1 : i + 2;
                var value = new StringBuilder();
                for (; j < text.Length; j++)
                {
                    if (text[j] == '\'')
                    {
                        if (j + 1 < text.Length && text[j + 1] == '\'') { value.Append('\''); j++; continue; }
                        break;
                    }
                    value.Append(text[j]);
                }
                if (j >= text.Length) throw new DashboardValidationException("Hay una cadena de texto sin cerrar");
                strings.Add(value.ToString());
                code.Append(" '§").Append(strings.Count - 1).Append("' ");
                i = j + 1;
                continue;
            }
            if (c == '[')
            {
                var end = text.IndexOf(']', i + 1);
                if (end < 0) throw new DashboardValidationException("Hay un nombre entre corchetes sin cerrar");
                var name = Regex.Replace(text[(i + 1)..end], @"[^\w#@]", "_");
                code.Append(name.StartsWith('#') || name.StartsWith('@') ? name : "b_" + name);
                i = end + 1;
                continue;
            }
            code.Append(c);
            i++;
        }
        return (code.ToString(), strings);
    }
}
