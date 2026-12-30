//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Seal.Model;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Seal.Helpers
{
    /// <summary>
    /// Checks the code (SQL, Razor scripts, JavaScript) written in a report XML against the <see cref="ReportCodeLevel"/> of the writer (web user, AI Agent).
    /// Each XML element is mapped to a property of the Seal.Model classes by reflection, the level required by a property or a class is given by <see cref="SealCodeAttribute"/>.
    /// Content above the level is refused only if it is new or modified: it is accepted if the same class and property have the same text in the report already saved.
    /// Removing content is always allowed, and the check applies only to the writing of a report (existing reports can always be executed).
    /// </summary>
    public static class ReportCodeGuard
    {
        class CodeItem
        {
            public string Key;
            public ReportCodeLevel Level;
            public string Message;
            //SQL text checked by SecurityUser.CheckSql
            public string Sql;
            public bool IsSqlStatement;
            //The source (SQL or NoSQL) of the item is already checked
            public bool SourceChecked;
        }

        /// <summary>
        /// Returns the view template of a given name (null if unknown), used to know the view parameters rendered as code. By default, the templates of the repository.
        /// </summary>
        public static Func<string, ReportViewTemplate> ViewTemplateResolver = (name) =>
        {
            try { return RepositoryServer.ViewTemplates.FirstOrDefault(i => i.Name == name); }
            catch { return null; }
        };

        //Namespaces of the type attribute read by XmlSerializer, in the same order
        static readonly XName[] _xsiTypeNames = new[] { "http://www.w3.org/2001/XMLSchema-instance", "http://www.w3.org/2000/10/XMLSchema-instance", "http://www.w3.org/1999/XMLSchema-instance" }.Select(i => XName.Get("type", i)).ToArray();
        //Encodings accepted for a report file
        static readonly HashSet<string> _reportEncodings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "utf-8", "utf-16", "utf-16le", "utf-16be" };
        static Dictionary<string, Type> _types = null;
        static readonly object _typesLock = new object();
        static readonly Regex _restrictionTokenRegex = new Regex(@"\[[\w\-]+\]", RegexOptions.Compiled);
        static readonly Regex _restrictionMetadataRegex = new Regex(@"^(\s|\(|\)|\bAND\b|\bOR\b|\bNOT\b|&&|\|\||!)*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        //Plain value of a parameter rendered without encoding: no quote, parenthesis, brace, angle bracket, equal sign, ampersand or backslash, and no start or end of a comment, so it cannot leave its JavaScript, CSS or HTML context
        static readonly Regex _plainValueRegex = new Regex(@"^(?!.*(/\*|\*/|//))[\p{L}\p{N}\s.,:;%#+\-/_*$!?|^~]*$", RegexOptions.Compiled | RegexOptions.Singleline);
        //Active HTML content: scripts, frames, embedded objects, event handlers, script URLs, controls attached to a form of the page (attributes form and formaction)
        static readonly Regex _activeHtmlRegex = new Regex(@"<\s*/?\s*(script|iframe|frame|frameset|object|embed|applet|link|meta|base|form|style|svg|math)\b|\bon[a-z]+\s*=|(javascript|vbscript|livescript)\s*:|data\s*:\s*text/html|\bsrcdoc\s*=|[\s""'/]form(action)?\s*=|expression\s*\(", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Checks a report XML.
        /// </summary>
        /// <param name="newXml">The report XML to write</param>
        /// <param name="existingXml">The XML of the report already saved (null or empty for a new report): its content is accepted as is</param>
        /// <param name="level">The level of the writer</param>
        /// <param name="trustedValues">Optional texts accepted for any property (e.g. the default scripts set by a tool)</param>
        /// <param name="user">Optional writer, used to check the reports referenced by view parameters (e.g. widget_exec_report): only the reports the user can execute are accepted</param>
        /// <returns>The list of the content refused (empty if the XML is accepted), in English</returns>
        public static List<string> Check(string newXml, string existingXml, ReportCodeLevel level, IEnumerable<string> trustedValues, SecurityUser user)
        {
            var result = new List<string>();
            if (level >= ReportCodeLevel.Scripts || string.IsNullOrWhiteSpace(newXml)) return result;

            XDocument newDoc;
            try
            {
                newDoc = XDocument.Parse(newXml);
            }
            catch (Exception ex)
            {
                result.Add($"the report XML is invalid ({ex.Message})");
                return result;
            }
            return Check(newDoc, existingXml, level, trustedValues, user);
        }

        /// <summary>
        /// Checks the content of a report file (upload, file renamed as a report): the bytes are read as <see cref="Report.LoadFromFile"/> reads the file. Only the UTF-8 and UTF-16 encodings are accepted.
        /// </summary>
        /// <param name="content">The bytes of the file</param>
        /// <param name="level">The level of the writer</param>
        /// <param name="user">Optional writer (see the overload with the XML text)</param>
        /// <returns>The list of the content refused (empty if the file is accepted), in English</returns>
        public static List<string> Check(byte[] content, ReportCodeLevel level, SecurityUser user)
        {
            var result = new List<string>();
            if (level >= ReportCodeLevel.Scripts || content == null || content.Length == 0) return result;

            XDocument newDoc;
            try
            {
                using (var stream = new MemoryStream(content))
                using (var reader = XmlReader.Create(stream)) newDoc = XDocument.Load(reader);
            }
            catch (Exception ex)
            {
                result.Add($"the report XML is invalid ({ex.Message})");
                return result;
            }
            var encoding = newDoc.Declaration?.Encoding;
            if (!string.IsNullOrEmpty(encoding) && !_reportEncodings.Contains(encoding))
            {
                result.Add($"the encoding '{encoding}' is not accepted for a report (use utf-8 or utf-16)");
                return result;
            }
            return Check(newDoc, null, level, null, user);
        }

        static List<string> Check(XDocument newDoc, string existingXml, ReportCodeLevel level, IEnumerable<string> trustedValues, SecurityUser user)
        {
            var result = new List<string>();
            var existingKeys = new HashSet<string>();
            if (!string.IsNullOrWhiteSpace(existingXml))
            {
                try
                {
                    var existingDoc = XDocument.Parse(existingXml);
                    foreach (var item in GetItems(existingDoc.Root, user)) existingKeys.Add(item.Key);
                }
                catch { /* an unreadable saved report gives no accepted content */ }
            }
            var trusted = new HashSet<string>((trustedValues ?? Enumerable.Empty<string>()).Where(i => !string.IsNullOrEmpty(i)).Select(Normalize));

            foreach (var item in GetItems(newDoc.Root, user))
            {
                if (existingKeys.Contains(item.Key)) continue;
                if (trusted.Contains(item.Key.Substring(item.Key.IndexOf('\n') + 1))) continue;
                var message = item.Level > level ? item.Message : null;
                if (message == null && item.Sql != null && user != null)
                {
                    var refusal = user.GetSqlRefusal(item.Sql, item.IsSqlStatement);
                    if (refusal != null) message = $"{item.Message.Replace("requires the Sql level", "is refused")}: {refusal}";
                }
                if (message != null && !result.Contains(message)) result.Add(message);
            }
            return result;
        }

        /// <summary>
        /// Checks a report XML without writer (see the overload with the user).
        /// </summary>
        public static List<string> Check(string newXml, string existingXml, ReportCodeLevel level, IEnumerable<string> trustedValues = null)
        {
            return Check(newXml, existingXml, level, trustedValues, null);
        }

        /// <summary>
        /// Writes a refused report write in the audit (AuditType.ReportCodeRefused).
        /// </summary>
        public static void LogRefusal(SecurityUser user, string path, ReportCodeLevel level, IEnumerable<string> messages, string origin)
        {
            Audit.LogAudit(AuditType.ReportCodeRefused, user, path, $"{origin}: content above the '{level}' level: {string.Join("; ", messages)}");
        }

        /// <summary>
        /// Normalizes a text for the comparison: trim, CRLF to LF.
        /// </summary>
        public static string Normalize(string text)
        {
            return (text ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Trim();
        }

        /// <summary>
        /// True if the HTML text contains active content (script, frame, embedded object, event handler, script URL...).
        /// </summary>
        public static bool HasActiveHtml(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (_activeHtmlRegex.IsMatch(text)) return true;
            //A browser decodes the character references of an attribute (final ';' optional) and ignores the control characters of a URL scheme
            return _scriptUrlRegex.IsMatch(_blankRegex.Replace(DecodeReferences(text), ""));
        }

        static string DecodeReferences(string text)
        {
            text = _characterReferenceRegex.Replace(text, m =>
            {
                var hexa = m.Groups[1].Success;
                var digits = (hexa ? m.Groups[1].Value : m.Groups[2].Value).TrimStart('0');
                if (digits.Length == 0 || digits.Length > 7) return "";
                var code = Convert.ToInt32(digits, hexa ? 16 : 10);
                return code < 0xFFFF && !char.IsSurrogate((char)code) ? ((char)code).ToString() : "";
            });
            return text.Replace("&colon;", ":").Replace("&Tab;", "").Replace("&NewLine;", "").Replace("&sol;", "/");
        }

        /// <summary>
        /// True if the value of a parameter rendered without encoding cannot leave its JavaScript, CSS or HTML context.
        /// </summary>
        public static bool IsPlainValue(string text)
        {
            return string.IsNullOrEmpty(text) || _plainValueRegex.IsMatch(text);
        }

        /// <summary>
        /// Public class of Seal.Model or Seal.Renderer having a given name (null if unknown), as resolved for an XML element.
        /// </summary>
        public static Type FindSealType(string name)
        {
            return !string.IsNullOrEmpty(name) && Types.TryGetValue(name, out Type type) ? type : null;
        }

        /// <summary>
        /// Code level required to write a property of a class (property and class <see cref="SealCodeAttribute"/>), Metadata if none.
        /// </summary>
        public static ReportCodeLevel GetRequiredLevel(Type type, PropertyInfo property)
        {
            var result = ReportCodeLevel.Metadata;
            var classAttribute = type != null ? GetAttribute(type) : null;
            if (classAttribute != null && classAttribute.Level > result) result = classAttribute.Level;
            var attribute = property != null && type != null ? GetAttribute(property, type) : null;
            if (attribute != null && attribute.Level > result) result = attribute.Level;
            return result;
        }

        /// <summary>
        /// True if the property of a class is rendered as HTML without encoding (active HTML requires the Scripts level).
        /// </summary>
        public static bool IsHtmlProperty(Type type, PropertyInfo property)
        {
            var attribute = property != null && type != null ? GetAttribute(property, type) : null;
            return attribute != null && attribute.Html;
        }

        static readonly RegexOptions _options = RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        //A CSS color: name, #hex, or rgb/rgba/hsl/hsla with numeric arguments
        static readonly Regex _colorRegex = new Regex(@"^(#([0-9a-f]{3}|[0-9a-f]{4}|[0-9a-f]{6}|[0-9a-f]{8})|[a-z]{3,30}|(rgb|rgba|hsl|hsla)\(\s*\d+(\.\d+)?(deg|%)?\s*(,\s*\d+(\.\d+)?%?\s*){2,3}\))$", _options);
        //A color of a list: quoted (no quote, backslash or new line inside) or not
        static readonly Regex _colorItemRegex = new Regex(@"\G\s*(?:(?<q>['""])(?<c>[^'""\\\r\n]*)\k<q>|(?<c>(?:rgba?|hsla?)\([^()]*\)|#[0-9a-f]+|[a-z]+))\s*(?<sep>,|$)", _options);
        //A pair label: color of a color mapping, the label is quoted (no quote, backslash, angle bracket or new line inside)
        static readonly Regex _colorMappingRegex = new Regex(@"\G\s*(?<q>['""])(?<l>[^'""\\<>\r\n]*)\k<q>\s*:\s*(?:(?<q2>['""])(?<c>[^'""\\\r\n]*)\k<q2>|(?<c>(?:rgba?|hsla?)\([^()]*\)|#[0-9a-f]+|[a-z]+))\s*(?<sep>,|$)", _options);
        static readonly Regex _cssDeclarationRegex = new Regex(@"^-{0,2}[a-z][a-z0-9\-]*\s*:\s*[^;]+$", _options);
        static readonly Regex _cssForbiddenRegex = new Regex(@"url\s*\(|expression\s*\(|@import|javascript\s*:|behavior\s*:|-moz-binding|[<>{}\\""]", _options);
        static readonly Regex _classRegex = new Regex(@"^[\w\- ]+$", _options);
        //text: text of the Free view
        static readonly HashSet<string> _htmlParameters = new HashSet<string>() { "model_summary", "report_summary", "restrictions_header", "restrictions_footer", "text", "map_tile_attribution" };
        //Script URL, in a text decoded and without blanks
        static readonly Regex _scriptUrlRegex = new Regex(@"(javascript|vbscript|livescript):|data:text/html", _options);
        static readonly Regex _characterReferenceRegex = new Regex(@"&#(?:x([0-9a-f]+)|([0-9]+));?", _options);
        static readonly Regex _blankRegex = new Regex(@"[\s\p{C}]+", _options);
        //Sort of a table: [column,'asc'] pairs. {LAST}: index of the last column or serie
        static readonly Regex _sortRegex = new Regex(@"^\[\s*(\d+|\{LAST\}(-\d+)?)\s*,\s*(['""])(asc|desc)\3\s*\](\s*,\s*\[\s*(\d+|\{LAST\}(-\d+)?)\s*,\s*(['""])(asc|desc)\8\s*\])*$", _options);
        static readonly Regex _seriesRegex = new Regex(@"^\s*(\d+|\{LAST\}(-\d+)?)(\s*;\s*(\d+|\{LAST\}(-\d+)?))*\s*$", _options);
        //Zones of a gauge: [stop,color] pairs
        static readonly Regex _gaugeColorsRegex = new Regex(@"^\[\s*\d*\.?\d+\s*,\s*(?<q>['""])(?<c>[^'""\\\r\n]*)\k<q>\s*\]$", _options);
        static readonly Regex _gaugeSeparatorRegex = new Regex(@"(?<=\])\s*,\s*(?=\[)", _options);
        //Identifier of a restriction, element, table...: the GUID of a restriction is a reference in the restriction expression
        static readonly Regex _guidRegex = new Regex(@"^[\w\-]+$", RegexOptions.Compiled);
        static readonly Regex _identifierRegex = new Regex(@"^[\p{L}_][\p{L}\p{N}_]*$", RegexOptions.Compiled);

        static string parseColors(string value, Regex itemRegex, Func<Match, string> format)
        {
            var items = new List<string>();
            int position = 0;
            while (position < value.Length)
            {
                var match = itemRegex.Match(value, position);
                if (!match.Success || match.Index != position) return null;
                if (!_colorRegex.IsMatch(match.Groups["c"].Value.Trim())) return null;
                items.Add(format(match));
                position = match.Index + match.Length;
                if (match.Groups["sep"].Value == "") break;
            }
            return position >= value.Length && items.Count > 0 ? string.Join(",", items) : null;
        }

        /// <summary>
        /// Checks the value of a view parameter rendered as code by its template (see ReportViewTemplate.RawParameterNames) against the type expected by the parameter:
        /// list of colors (*_colors), color mappings (*_color_mappings), CSS declarations (*_css, style), CSS classes (*_class, class), HTML without active content
        /// (model_summary, report_summary, restrictions_header, restrictions_footer), report to execute (widget_exec_report). A plain value is always accepted.
        /// Returns null if the value is accepted with its canonical form, otherwise the reason of the refusal (the value then requires the Scripts level).
        /// </summary>
        /// <param name="name">Parameter name</param>
        /// <param name="value">Parameter value</param>
        /// <param name="user">Optional writer: a report path must be a report he can execute</param>
        /// <param name="canonical">Value to save (rewritten for the colors and the color mappings)</param>
        public static string CheckRawParameter(string name, string value, SecurityUser user, out string canonical)
        {
            canonical = value;
            value = (value ?? "").Trim();
            if (IsPlainValue(value)) return null;
            name = name ?? "";
            const string plainHint = "use a value of its list or a plain value (no quote, parenthesis, brace, angle bracket, equal sign, ampersand, backslash or comment)";

            if (name == "additional_js") return "it is JavaScript";

            if (name == "data_tables_sort_configuration")
            {
                return _sortRegex.IsMatch(value) ? null : "expected a list of [column,'asc'] or [column,'desc'], e.g. [0,'asc'],[{LAST},'desc']";
            }

            if (name == "chartjs_label_series" && _seriesRegex.IsMatch(value)) return null;

            if (name == "gauge_colors")
            {
                var zones = _gaugeSeparatorRegex.Split(value.TrimEnd(',', ' ', '\r', '\n', '\t')).Select(i => _gaugeColorsRegex.Match(i.Trim())).ToList();
                if (zones.Any(i => !i.Success || !_colorRegex.IsMatch(i.Groups["c"].Value.Trim()))) return "expected a list of [stop,color] pairs, e.g. [0.3,'#30B32D'],[1,'red'] (stop between 0 and 1, colors as CSS names, #hex, rgb/rgba/hsl/hsla)";
                return null;
            }

            if (name.EndsWith("_color"))
            {
                return _colorRegex.IsMatch(value) ? null : $"expected a color (CSS name, #hex, rgb/rgba/hsl/hsla), or {plainHint}";
            }

            if (name.EndsWith("_colors"))
            {
                var inner = value.StartsWith("[") && value.EndsWith("]") ? value.Substring(1, value.Length - 2) : value;
                var result = parseColors(inner, _colorItemRegex, m => "'" + m.Groups["c"].Value.Trim() + "'");
                if (result == null) return $"expected a list of colors, e.g. ['#1f77b4','green','rgba(255,0,0,0.5)'] (CSS names, #hex, rgb/rgba/hsl/hsla), or {plainHint}";
                canonical = "[" + result + "]";
                return null;
            }

            if (name.EndsWith("_color_mappings"))
            {
                var result = parseColors(value, _colorMappingRegex, m => "'" + m.Groups["l"].Value + "':'" + m.Groups["c"].Value.Trim() + "'");
                if (result == null) return "expected label and color pairs, e.g. 'ok':'green','ko':'#ff0000' (labels quoted without quote, backslash, angle bracket or new line; colors as CSS names, #hex, rgb/rgba/hsl/hsla)";
                canonical = result;
                return null;
            }

            if (name.EndsWith("_css") || name == "style")
            {
                var declarations = value.Split(';').Select(i => i.Trim()).Where(i => i != "").ToList();
                if (_cssForbiddenRegex.IsMatch(value) || declarations.Count == 0 || declarations.Any(i => !_cssDeclarationRegex.IsMatch(i)))
                    return "expected CSS declarations 'property: value;' without url(, expression(, @import, angle bracket, brace, double quote or backslash";
                canonical = string.Join(" ", declarations.Select(i => i + ";"));
                return null;
            }

            if (name.EndsWith("_class") || name == "class")
            {
                if (!_classRegex.IsMatch(value)) return "expected CSS class names separated by spaces (letters, digits, '-' and '_')";
                canonical = string.Join(" ", value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                return null;
            }

            if (_htmlParameters.Contains(name))
            {
                if (HasActiveHtml(value)) return "the HTML contains active content (script, frame, embedded object, event handler or script URL)";
                return null;
            }

            if (name == "widget_exec_report")
            {
                var error = "expected the path of an existing report you can execute, e.g. \\Folder\\Report.srex";
                if (value.IndexOfAny(new[] { '"', '\'', '<', '>', '&', '\r', '\n' }) >= 0 || value.Contains("..") || !value.EndsWith("." + Repository.SealReportFileExtension, StringComparison.OrdinalIgnoreCase)) return error;
                try
                {
                    var path = FileHelper.ConvertOSFilePath(value);
                    if (path.StartsWith(SWIFolder.GetRepositoryRoot())) return error;
                    var repository = user?.Security?.Repository ?? Repository.Instance;
                    var fullPath = System.IO.Path.GetFullPath(user != null ? user.GetFullPath(path) : repository.ReportsFolder + path);
                    var roots = new List<string>() { System.IO.Path.GetFullPath(repository.ReportsFolder) };
                    if (user != null) roots.Add(System.IO.Path.GetFullPath(repository.GetPersonalFolder(user)));
                    if (!roots.Any(i => fullPath.StartsWith(i.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) return error;
                    if (!System.IO.File.Exists(fullPath)) return error;
                    if (user != null && !user.HasFolderRight(System.IO.Path.GetDirectoryName(fullPath), (int)FolderRight.Execute)) return error;
                }
                catch { return error; }
                return null;
            }
            return plainHint;
        }

        static Dictionary<string, Type> Types
        {
            get
            {
                lock (_typesLock)
                {
                    if (_types == null)
                    {
                        _types = new Dictionary<string, Type>();
                        foreach (var type in typeof(Report).Assembly.GetTypes().Where(i => i.IsClass && i.IsPublic && (i.Namespace == "Seal.Model" || i.Namespace == "Seal.Renderer")).OrderBy(i => i.Namespace == "Seal.Model" ? 0 : 1))
                        {
                            if (!_types.ContainsKey(type.Name)) _types.Add(type.Name, type);
                        }
                    }
                    return _types;
                }
            }
        }

        /// <summary>
        /// Type of an XML element: its xsi:type or its name if they designate a Seal class compatible with the expected type, otherwise the expected type.
        /// </summary>
        static Type ResolveType(XElement element, Type expected)
        {
            var xsiType = _xsiTypeNames.Select(i => element.Attribute(i)).FirstOrDefault(i => i != null)?.Value.Trim();
            foreach (var name in new[] { xsiType, element.Name.LocalName })
            {
                if (!string.IsNullOrEmpty(name) && Types.TryGetValue(name, out Type type) && (expected == null || expected.IsAssignableFrom(type))) return type;
            }
            return expected;
        }

        /// <summary>
        /// True if the type attribute of the element replaces the expected class by another one: never written by Seal, and the rules of the expected class would not be applied (e.g. a column of a table typed as a ReportElement)
        /// </summary>
        static bool HasOtherType(XElement element, Type expected)
        {
            var xsiType = _xsiTypeNames.Select(i => element.Attribute(i)).FirstOrDefault(i => i != null)?.Value.Trim();
            return !string.IsNullOrEmpty(xsiType) && xsiType != (expected?.Name ?? element.Name.LocalName);
        }

        static void VisitTyped(XElement element, Type expected, List<CodeItem> items, ReportCodeLevel inheritedLevel, SecurityUser user)
        {
            if (HasOtherType(element, expected))
            {
                var sb = new StringBuilder();
                AppendCanonical(sb, element);
                items.Add(new CodeItem() { Key = "Type|" + element.Name.LocalName + "\n" + sb.ToString(), Level = ReportCodeLevel.Scripts, Message = $"the type attribute of the element <{element.Name.LocalName}> is not accepted, remove it" });
            }
            Visit(element, ResolveType(element, expected), items, inheritedLevel, user);
        }

        /// <summary>
        /// Property declared by the type or its nearest base class (a property hidden with 'new', e.g. ReportRestriction.SQL, is found first).
        /// </summary>
        static PropertyInfo FindProperty(Type type, string name)
        {
            for (var current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                var property = current.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (property != null) return property;
            }
            return null;
        }

        static SealCodeAttribute GetAttribute(PropertyInfo property, Type type)
        {
            var direct = property.GetCustomAttribute<SealCodeAttribute>(false);
            var attribute = direct ?? property.GetCustomAttribute<SealCodeAttribute>(true);
            if (attribute == null) return null;
            //Not applied to a derived class (e.g. MetaColumn.Name for a ReportElement)
            if (!attribute.ApplyToDerived && (direct == null || property.DeclaringType != type)) return null;
            return attribute;
        }

        static SealCodeAttribute GetAttribute(Type type)
        {
            var attribute = type.GetCustomAttribute<SealCodeAttribute>(true);
            if (attribute != null && !attribute.ApplyToDerived && type.GetCustomAttribute<SealCodeAttribute>(false) == null) return null;
            return attribute;
        }

        static Type GetItemType(Type type)
        {
            if (type == null || type == typeof(string)) return null;
            if (type.IsArray) return type.GetElementType();
            if (type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type)) return type.GetGenericArguments().FirstOrDefault();
            return null;
        }

        static string GetLabel(XElement element, Type type)
        {
            string kind;
            switch (type?.Name)
            {
                case nameof(Report): return "the report";
                case nameof(ReportElement): kind = "element"; break;
                case nameof(ReportRestriction): kind = "restriction"; break;
                case nameof(ReportModel): kind = "model"; break;
                case nameof(ReportView): kind = "view"; break;
                case nameof(ReportTask): kind = "task"; break;
                case nameof(ReportOutput): kind = "output"; break;
                case nameof(ReportSource): kind = "source"; break;
                case nameof(MetaEnum): kind = "enumerated list"; break;
                case nameof(MetaTable): kind = "table"; break;
                case nameof(MetaColumn): kind = "column"; break;
                case nameof(MetaJoin): kind = "join"; break;
                case nameof(MetaConnection): kind = "connection"; break;
                case nameof(Parameter): kind = "parameter"; break;
                case nameof(OutputParameter): kind = "parameter"; break;
                default: kind = type?.Name ?? element.Name.LocalName; break;
            }
            //Elements and restrictions: the display name or the column name, the element GUID only if there is none
            var name = new[] { "DisplayNameEl", "Name", "DisplayName", "Alias" }.Select(i => (string)element.Element(i)).FirstOrDefault(i => !string.IsNullOrWhiteSpace(i));
            if (!string.IsNullOrEmpty(name)) return $"{kind} '{name.Trim()}'";
            var guid = (string)element.Element("GUID");
            var article = "aeiou".Contains(char.ToLowerInvariant(kind[0])) ? "an" : "a";
            return string.IsNullOrWhiteSpace(guid) ? $"{article} {kind}" : $"{article} {kind} (GUID {guid.Trim()})";
        }

        /// <summary>
        /// Canonical text of an element (formatting ignored) used to compare a class marked by <see cref="SealCodeAttribute"/>.
        /// </summary>
        static void AppendCanonical(StringBuilder sb, XElement element)
        {
            sb.Append('<').Append(element.Name.LocalName).Append('>');
            if (element.HasElements) foreach (var child in element.Elements()) AppendCanonical(sb, child);
            else sb.Append(Normalize(element.Value));
            sb.Append("</").Append(element.Name.LocalName).Append('>');
        }

        static IEnumerable<CodeItem> GetItems(XElement root, SecurityUser user)
        {
            var items = new List<CodeItem>();
            if (root != null) Visit(root, typeof(Report), items, ReportCodeLevel.Metadata, user);
            return items;
        }

        // inheritedLevel: level required by every text of the element (e.g. the parameters of a table template)
        static void Visit(XElement element, Type type, List<CodeItem> items, ReportCodeLevel inheritedLevel, SecurityUser user)
        {
            var label = GetLabel(element, type);
            var firstItem = items.Count;
            if (type != null)
            {
                var classAttribute = GetAttribute(type);
                if (classAttribute != null && classAttribute.Level > ReportCodeLevel.Metadata)
                {
                    var sb = new StringBuilder();
                    AppendCanonical(sb, element);
                    items.Add(new CodeItem() { Key = type.Name + "|\n" + sb.ToString(), Level = classAttribute.Level, Message = $"the {label} requires the {classAttribute.Level} level" });
                }
                if (typeof(ReportView).IsAssignableFrom(type)) VisitViewParameters(element, label, items, (string)element.Element("TemplateName"), "Parameters", user);
                else if (typeof(Seal.Renderer.RootRenderer).IsAssignableFrom(type)) VisitRendererParameters(element, label, items);
                else if (typeof(ReportOutput).IsAssignableFrom(type))
                {
                    VisitViewParameters(element, label, items, null, "ViewParameters", user);
                    VisitOutput(element, label, items, user);
                }
            }

            foreach (var child in element.Elements())
            {
                var name = child.Name.LocalName;
                var property = type != null ? FindProperty(type, name) : null;
                if (!child.HasElements)
                {
                    VisitText(child, type, property, label, items, inheritedLevel);
                    continue;
                }

                //A level set on a list or object property applies to all its texts
                var childLevel = inheritedLevel;
                var attribute = property != null ? GetAttribute(property, type) : null;
                if (attribute != null && attribute.Level > childLevel) childLevel = attribute.Level;

                var itemType = GetItemType(property?.PropertyType);
                if (itemType != null || property == null)
                {
                    //List: each child element is an item
                    foreach (var subChild in child.Elements())
                    {
                        if (subChild.HasElements) VisitTyped(subChild, itemType, items, childLevel, user);
                        else VisitText(subChild, null, null, label, items, childLevel);
                    }
                }
                else VisitTyped(child, property.PropertyType, items, childLevel, user);
            }

            if (type == typeof(ReportModel) || type == typeof(ReportSource)) CheckLinqItems(element, type, items, firstItem, user);
        }

        /// <summary>
        /// The SQL texts of a model or of a source are C# code if the source is NoSQL: they are inserted in the LINQ query, compiled and executed on the server. They require the Scripts level.
        /// </summary>
        static void CheckLinqItems(XElement element, Type type, List<CodeItem> items, int firstItem, SecurityUser user)
        {
            var isLinq = type == typeof(ReportModel) ? IsLinqModel(element, user) : IsNoSQLSource(element, user);
            foreach (var item in items.Skip(firstItem).Where(i => !i.SourceChecked))
            {
                //A sub-model has its own source: it is already checked
                item.SourceChecked = true;
                if (!isLinq || item.Level != ReportCodeLevel.Sql) continue;
                item.Level = ReportCodeLevel.Scripts;
                item.Message = item.Message.Replace("requires the Sql level", "requires the Scripts level") + " (C# code of a LINQ query: the data source is NoSQL)";
                item.Sql = null;
                //Not the same content as the SQL of a saved model which becomes a LINQ model
                item.Key = "LINQ|" + item.Key;
            }
        }

        //Source of a model as found by ReportModel.Source. If it is not sure (several sources or none for the GUID), a NoSQL source of the report is enough.
        static bool IsLinqModel(XElement model, SecurityUser user)
        {
            var sources = model.Document.Root.Elements("Sources").Elements().ToList();
            var guid = (string)model.Element("SourceGUID");
            var candidates = sources.Where(i => guid != null && ((string)i.Element("GUID") == guid || (string)i.Element("MetaSourceGUID") == guid)).ToList();
            return (candidates.Count > 0 ? candidates : sources).Any(i => IsNoSQLSource(i, user));
        }

        //The flag of the repository source replaces the one of the report. An unknown source is seen as NoSQL.
        static bool IsNoSQLSource(XElement source, SecurityUser user)
        {
            if (source.Elements("IsNoSQL").Any(i => i.Value.Trim() == "true" || i.Value.Trim() == "1")) return true;
            var guid = (string)source.Element("MetaSourceGUID");
            if (string.IsNullOrEmpty(guid)) return false;
            try
            {
                var metaSource = (user?.Security?.Repository ?? Repository.Instance).FindSource(guid);
                return metaSource == null || metaSource.IsNoSQL;
            }
            catch { return true; }
        }

        /// <summary>
        /// Parameters of a view (or the view parameters of an output): a value must be a value of the template list, a value of the expected type or a plain value, otherwise it is code (Scripts level).
        /// Any text is accepted only for a parameter declared with <see cref="Parameter.IsText"/> and never rendered without encoding by the view template. An unknown parameter is not a text.
        /// </summary>
        static void VisitViewParameters(XElement element, string label, List<CodeItem> items, string templateName, string listName, SecurityUser user)
        {
            //XmlSerializer adds the items of every list having this name: all of them are checked
            var parameters = element.Elements(listName).Elements().ToList();
            if (parameters.Count == 0) return;

            //For an output, the view is not known here: the parameters rendered as code by any view template
            var templates = new List<ReportViewTemplate>();
            if (!string.IsNullOrEmpty(templateName))
            {
                //Same name as the view: the names of the previous versions are converted
                var template = ViewTemplateResolver?.Invoke(ReportView.GetCurrentTemplateName(templateName));
                if (template != null) templates.Add(template);
            }
            //No template or unknown template: all of them
            if (templates.Count == 0)
            {
                try { templates.AddRange(RepositoryServer.ViewTemplates); } catch { }
            }

            foreach (var parameter in parameters)
            {
                var name = (string)parameter.Element("Name");
                var value = Normalize((string)parameter.Element("Value"));
                if (string.IsNullOrEmpty(name) || IsPlainValue(value)) continue;
                var isRaw = templates.Any(i => i.RawParameterNames.Contains(name));
                var definitions = templates.Where(i => isRaw ? i.RawParameterNames.Contains(name) : i.Parameters.Exists(j => j.Name == name)).Select(i => i.Parameters.FirstOrDefault(j => j.Name == name)).ToList();
                //A free text encoded by the template
                if (!isRaw && definitions.Count > 0 && definitions.All(i => i.IsText)) continue;
                //A value of the list proposed by the template is safe
                if (definitions.Count > 0 && definitions.All(i => i != null && i.Enums != null && i.EnumValues.Contains(value))) continue;
                //A value of the expected type (colors, CSS, HTML without active content, report path) is safe
                var error = CheckRawParameter(name, value, user, out _);
                if (error == null) continue;
                var reason = isRaw ? "is rendered as code (JavaScript, CSS or HTML)" : (definitions.Count > 0 ? "is not declared as a text by the view template" : "is unknown in the view template");
                items.Add(new CodeItem()
                {
                    Key = "Parameter|" + name + "\n" + value,
                    Level = ReportCodeLevel.Scripts,
                    Message = $"the value of the parameter '{name}' of {label} {reason} and requires the Scripts level: {error}"
                });
            }
        }

        /// <summary>
        /// Parameters of a renderer (Excel, PDF, etc.): the logo must be a file of the images folder of the views, the header and the footer of the PDF cannot contain active HTML. Anything else requires the Scripts level.
        /// </summary>
        static void VisitRendererParameters(XElement element, string label, List<CodeItem> items)
        {
            foreach (var parameter in element.Elements("Parameters").Elements())
            {
                var name = ((string)parameter.Element("Name") ?? "").Trim();
                var value = Normalize((string)parameter.Element("Value"));
                if (value == "") continue;
                string reason = null;
                if (name == "header_logo_file")
                {
                    if (value.IndexOf(':') >= 0 || value.StartsWith('/') || value.StartsWith('\\') || value.Split('/', '\\').Any(i => i.Trim() == ".."))
                        reason = "expected the name of a file of the repository folder 'Views\\img'";
                }
                else if ((name == "header_template" || name == "footer_template") && HasActiveHtml(value))
                    reason = "the HTML contains active content (script, frame, embedded object, event handler or script URL)";
                if (reason == null) continue;
                items.Add(new CodeItem() { Key = "RendererParameter|" + name + "\n" + value, Level = ReportCodeLevel.Scripts, Message = $"the value of the parameter '{name}' of {label} requires the Scripts level: {reason}" });
            }
        }

        /// <summary>
        /// Output of a report: the result must be generated in a folder the writer can edit, with his own identity (user name and groups). Anything else requires the Scripts level.
        /// </summary>
        static void VisitOutput(XElement element, string label, List<CodeItem> items, SecurityUser user)
        {
            void refuse(string name, string value, string reason) => items.Add(new CodeItem() { Key = "ReportOutput|" + name + "\n" + value, Level = ReportCodeLevel.Scripts, Message = $"the {name} of {label} requires the Scripts level: {reason}" });

            var folderPath = Normalize((string)element.Element("FolderPath"));
            if (folderPath != "" && IsLocalFolderOutput(((string)element.Element("OutputDeviceGUID") ?? "").Trim(), user) && !CanWriteFolder(folderPath, user))
                refuse("FolderPath", folderPath, "expected an existing folder of the reports or your personal folder where you have the right to edit");

            var userName = Normalize((string)element.Element("UserName"));
            if (userName != "" && (user == null || (userName != user.Name && userName != user.WebUserName)))
                refuse("UserName", userName, "the output can only be generated with your own user name");

            var userGroups = Normalize((string)element.Element("UserGroups"));
            if (userGroups != "" && userGroups.Split(';', '\n').Select(i => i.Trim()).Any(i => i != "" && (user == null || !user.SecurityGroups.Exists(j => j.Name == i))))
                refuse("UserGroups", userGroups, "the output can only be generated with your own security groups");
        }

        //The folder of the other devices (file server, SharePoint, email) is not on this server. An unknown device is checked as a local folder.
        static bool IsLocalFolderOutput(string deviceGUID, SecurityUser user)
        {
            try
            {
                var device = (user?.Security?.Repository ?? Repository.Instance).Devices.FirstOrDefault(i => i.GUID == deviceGUID);
                return device == null || device is OutputFolderDevice;
            }
            catch { return true; }
        }

        static bool CanWriteFolder(string folderPath, SecurityUser user)
        {
            if (user == null) return false;
            try
            {
                var repository = user.Security?.Repository ?? Repository.Instance;
                var path = repository.ReplaceRepositoryKeyword(folderPath).Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
                if (!Path.IsPathFullyQualified(path)) return false;
                return user.HasFolderRight(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), (int)FolderRight.Edit);
            }
            catch { return false; }
        }

        static void VisitText(XElement element, Type type, PropertyInfo property, string label, List<CodeItem> items, ReportCodeLevel inheritedLevel)
        {
            var text = Normalize(element.Value);
            if (string.IsNullOrEmpty(text)) return;

            var className = type?.Name ?? "";
            var propertyName = property?.Name ?? element.Name.LocalName;
            //An option not set, or a table alias which is a plain identifier
            if (inheritedLevel == ReportCodeLevel.Metadata && property?.PropertyType == typeof(bool) && (text == "false" || text == "0")) return;
            if (inheritedLevel == ReportCodeLevel.Metadata && (type == typeof(MetaTable) || type == typeof(ReportModel)) && propertyName == nameof(MetaTable.Alias) && _identifierRegex.IsMatch(text)) return;
            var level = ReportCodeLevel.Metadata;
            string message = null;

            //The name of a parameter only identifies it, its value is the input
            if (inheritedLevel > level && !(type != null && typeof(Parameter).IsAssignableFrom(type) && propertyName == "Name"))
            {
                level = inheritedLevel;
                message = $"the {propertyName} of {label} requires the {level} level (input of a script executed on the server)";
            }

            var attribute = property != null ? GetAttribute(property, type) : null;
            if (attribute != null && attribute.Level > level)
            {
                level = attribute.Level;
                message = $"the {propertyName} of {label} requires the {level} level";
            }

            //HTML rendered as is: active content (script, frame, event handler...) is code
            if (attribute != null && attribute.Html && level < ReportCodeLevel.Scripts && HasActiveHtml(text))
            {
                level = ReportCodeLevel.Scripts;
                message = $"the {propertyName} of {label} contains active HTML (script, frame, embedded object, event handler or script URL) and requires the Scripts level";
            }

            if (type == typeof(ReportModel) && (propertyName == "Restriction" || propertyName == "AggregateRestriction"))
            {
                //Restriction expression: only [GUID], AND, OR, NOT and parentheses at the Metadata level; GUIDs are ignored for the comparison (they may be regenerated)
                if (!_restrictionMetadataRegex.IsMatch(_restrictionTokenRegex.Replace(text, " ")) && level < ReportCodeLevel.Sql)
                {
                    level = ReportCodeLevel.Sql;
                    message = $"the {propertyName} expression of {label} requires the Sql level (only restriction references [GUID], AND, OR, NOT and parentheses are allowed at the Metadata level)";
                }
                text = _restrictionTokenRegex.Replace(text, "[]");
            }

            //A GUID is a reference used to replace texts in the restriction expressions: never another text
            if (propertyName == "GUID" && level < ReportCodeLevel.Scripts && !_guidRegex.IsMatch(text))
            {
                level = ReportCodeLevel.Scripts;
                message = $"the GUID of {label} is not valid (only letters, digits, '-' and '_')";
            }

            //A text starting with '@' is compiled as a Razor script
            if (text.StartsWith("@") && level < ReportCodeLevel.Scripts)
            {
                level = ReportCodeLevel.Scripts;
                message = $"the {propertyName} of {label} starts with '@' (Razor script) and requires the Scripts level";
            }

            if (level == ReportCodeLevel.Metadata) return;
            var isStatement = propertyName == "Sql" && (type == typeof(MetaTable) || type == typeof(MetaEnum));
            items.Add(new CodeItem() { Key = className + "|" + propertyName + "\n" + text, Level = level, Message = message, Sql = level == ReportCodeLevel.Sql ? element.Value : null, IsSqlStatement = isStatement });
        }
    }
}
