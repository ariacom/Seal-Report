//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Seal.Helpers
{
    /// <summary>
    /// Checks a SQL text written by a user or an AI Agent: one read statement only. It is a simple analysis of the text, called by the script set in <see cref="Seal.Model.SecurityUser.CheckSql"/>:
    /// it refuses what it cannot read for sure or what the databases read differently (a backslash in a string, a dollar quote, nested comments, a comment or a string crossing the end of a bracket...), and the rights of the database account stay the real protection.
    /// </summary>
    public static class SqlGuard
    {
        static readonly Regex _firstWordRegex = new Regex(@"^[\s(]*(SELECT|WITH)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        //Allowed by the syntax of a read statement: a data-modifying common table expression, SELECT INTO. The others: SQL Server needs no semicolon between two statements
        static readonly Regex _writeWordRegex = new Regex(@"\b(INSERT|UPDATE|DELETE|MERGE|INTO|DROP|TRUNCATE|ALTER|CREATE|EXEC|EXECUTE|GRANT|REVOKE|DENY|SHUTDOWN|DBCC|BACKUP|RESTORE)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex _oracleQuoteRegex = new Regex(@"(^|\W)n?q$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex _notNameRegex = new Regex(@"[;'""\[\]#\r\n]|--|/\*", RegexOptions.Compiled);
        static readonly Regex _dollarQuoteRegex = new Regex(@"\$\w*\$", RegexOptions.Compiled);

        /// <summary>
        /// Checks a SQL text.
        /// </summary>
        /// <param name="sql">The SQL text</param>
        /// <param name="isStatement">True for a complete statement (it must start with SELECT or WITH), false for a part of a statement (a clause, an expression)</param>
        /// <returns>Null if the text is accepted, otherwise the reason of the refusal, in English</returns>
        public static string Check(string sql, bool isStatement = true)
        {
            var code = GetCode(sql, out string error);
            if (error != null) return error;

            var trimmed = code.TrimEnd();
            if (isStatement && trimmed.EndsWith(";")) trimmed = trimmed.Substring(0, trimmed.Length - 1);
            if (trimmed.Contains(';')) return "only one SQL statement is allowed";
            if (isStatement && !_firstWordRegex.IsMatch(trimmed)) return "only a SELECT or WITH statement is allowed";
            if (_dollarQuoteRegex.IsMatch(trimmed)) return "a dollar quote is not allowed";

            var match = _writeWordRegex.Match(trimmed);
            if (match.Success) return $"the keyword {match.Value.ToUpperInvariant()} is not allowed";
            return null;
        }

        /// <summary>
        /// Returns the SQL text without its comments, with its strings and quoted identifiers emptied.
        /// </summary>
        static string GetCode(string sql, out string error)
        {
            error = null;
            var result = new StringBuilder();
            sql = sql ?? "";
            //Positions where a database may read the text in another way: end of a name in brackets (SQL Server, SQLite), end of a line having a '#' (comment in MySQL).
            //No comment, string or quoted name can cross them: all the databases then read the same code after the position.
            var limits = new HashSet<int>();
            int i = 0;
            while (i < sql.Length)
            {
                var c = sql[i];
                var start = i;
                if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
                {
                    //Not a comment in MySQL without a space
                    if (i + 2 < sql.Length && sql[i + 2] > ' ') { error = "a space is required after '--'"; return null; }
                    while (i < sql.Length && sql[i] != '\n')
                    {
                        //End of the comment in PostgreSQL only
                        if (sql[i] == '\r' && i + 1 < sql.Length && sql[i + 1] != '\n') { error = "a carriage return without line feed is not allowed in a comment"; return null; }
                        i++;
                    }
                    result.Append(' ');
                }
                else if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
                {
                    //A comment executed by MySQL or MariaDB
                    if (i + 2 < sql.Length && (sql[i + 2] == '!' || (sql[i + 2] == 'M' && i + 3 < sql.Length && sql[i + 3] == '!'))) { error = "this comment is not allowed"; return null; }
                    var end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (end < 0) { error = "a comment is not closed"; return null; }
                    //Comments are nested in PostgreSQL and SQL Server only
                    if (sql.IndexOf("/*", i + 2, end + 1 - i - 2, StringComparison.Ordinal) >= 0) { error = "a comment in a comment is not allowed"; return null; }
                    i = end + 2;
                    result.Append(' ');
                }
                else if (c == '\'' || c == '"' || c == '`')
                {
                    //Oracle: q'[...]'
                    if (c == '\'' && _oracleQuoteRegex.IsMatch(result.ToString(Math.Max(0, result.Length - 3), Math.Min(3, result.Length)))) { error = "a string starting with q' is not allowed"; return null; }
                    i++;
                    bool closed = false;
                    while (i < sql.Length)
                    {
                        //The meaning of a backslash depends on the database and on the string: E'\'' is one quote in PostgreSQL, '\' is one backslash
                        if (sql[i] == '\\') { error = "a backslash in a string or in a quoted name is not allowed"; return null; }
                        if (sql[i] == c)
                        {
                            if (i + 1 < sql.Length && sql[i + 1] == c) { i += 2; continue; }
                            closed = true;
                            i++;
                            break;
                        }
                        i++;
                    }
                    if (!closed) { error = "a string or a quoted name is not closed"; return null; }
                    //The backtick is a quote in MySQL and SQLite only
                    if (c == '`' && _notNameRegex.IsMatch(sql.Substring(start + 1, i - start - 2))) { error = "this name between backticks is not allowed"; return null; }
                    result.Append(c).Append(c);
                }
                else
                {
                    if (c == '[')
                    {
                        //First ']', and the end of the name if ']]' is one bracket (SQL Server)
                        var end = sql.IndexOf(']', i);
                        if (end >= 0) limits.Add(end);
                        while (end >= 0 && end + 1 < sql.Length && sql[end + 1] == ']') end = end + 2 < sql.Length ? sql.IndexOf(']', end + 2) : -1;
                        if (end >= 0) limits.Add(end);
                    }
                    else if (c == '#')
                    {
                        var end = sql.IndexOf('\n', i);
                        if (end >= 0) limits.Add(end);
                    }
                    result.Append(c);
                    i++;
                    continue;
                }
                if (limits.Any(j => j >= start && j < i)) { error = "a comment, a string or a quoted name is not closed before the end of a bracket or of a line having a '#'"; return null; }
            }
            return result.ToString();
        }
    }
}
