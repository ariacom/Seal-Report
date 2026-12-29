//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using PuppeteerSharp;
using Seal.Helpers;
using Seal.Model;
using Seal.Renderer;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;

namespace Seal.AI
{
    /// <summary>
    /// Operation of the AI tool report_patch_xml on the XML of a report
    /// </summary>
    public class AIPatchOperation
    {
        /// <summary>
        /// 'set' (text of the elements or attributes selected, or replace the elements by an XML fragment), 'insert' (XML fragment) or 'remove'
        /// </summary>
        public string Op;

        /// <summary>
        /// XPath selecting the target nodes, e.g. /Report/Models/ReportModel[Name='Model']/Elements
        /// </summary>
        public string XPath;

        /// <summary>
        /// Text for 'set'
        /// </summary>
        public string Value;

        /// <summary>
        /// XML fragment for 'insert', or for 'set' to replace the selected elements
        /// </summary>
        public string Xml;

        /// <summary>
        /// Position of an 'insert': append (last child, default), prepend (first child), before or after (sibling)
        /// </summary>
        public string Position;
    }

    /// <summary>
    /// Writes the reports of the AI tools report_create_from_xml and report_patch_xml: report code level check, validation of the references to the data sources
    /// (columns, joins, enumerated lists), restrictions and internal GUIDs, record limit, save, then test execution and rendering of the views.
    /// </summary>
    public class AIReportWriter
    {
        /// <summary>
        /// Record limit set on the models of the reports written by the AI agent when they have no positive limit
        /// </summary>
        public const int DefaultMaxNumberOfRecords = 5000;

        /// <summary>
        /// Maximum duration of the test execution
        /// </summary>
        public const int TestTimeoutSeconds = 30;

        /// <summary>
        /// Maximum number of operations of a patch
        /// </summary>
        public const int MaxPatchOperations = 100;

        /// <summary>
        /// Maximum height in pixels of the picture of the rendered report
        /// </summary>
        public static int MaxPictureHeight = 2400;

        const string XsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";
        const string XsdNamespace = "http://www.w3.org/2001/XMLSchema";

        readonly AIToolConfiguration _tool;

        /// <summary>
        /// Constructor for the tool executing the call
        /// </summary>
        public AIReportWriter(AIToolConfiguration tool)
        {
            _tool = tool;
        }

        string ToolName => _tool?.Name ?? "report_create_from_xml";
        SecurityUser SecurityContext => _tool?.CurrentToolCall?.SecurityContext;
        Repository Repository => _tool != null ? _tool.GetRepository() : Repository.Instance;

        void log(string message)
        {
            _tool?.CurrentToolCall?.LogMessage(message);
        }

        #region Paths

        Dictionary<string, string> getRoots()
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Reports"] = Repository.ReportsFolder,
                ["Personal"] = Repository.GetPersonalFolder(SecurityContext),
            };
        }

        /// <summary>
        /// Restores the backslashes of a path read as JSON escapes by the model (e.g. "Personal\new.srex" sent unescaped arrives as
        /// 'Personal' + new line + 'ew.srex'): a path never contains these control characters.
        /// </summary>
        public static string RestoreJsonEscapes(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            return path.Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\f", "\\f").Replace("\b", "\\b");
        }

        /// <summary>
        /// Full path of a report to create from its path relative to a root (Reports or Personal, Reports by default). Returns an error or null.
        /// </summary>
        public string ResolveNewReportPath(string path, out string fullPath)
        {
            fullPath = null;
            path = FileHelper.ConvertOSFilePath(RestoreJsonEscapes(path ?? ""));
            var roots = getRoots();
            //A folder is not a report path: 'Personal\' would resolve outside the user's folders and end in a misleading 'write access denied'
            if (string.IsNullOrWhiteSpace(path) || path.EndsWith(Path.DirectorySeparatorChar) || roots.ContainsKey(path))
                return $"Error: 'path' must end with a report file name, for instance '{path.TrimEnd(Path.DirectorySeparatorChar)}{Path.DirectorySeparatorChar}my_report.srex' (got the folder '{path}'). You have not been denied access: call the tool again with a file name.";

            foreach (var kv in roots)
            {
                if (path.StartsWith(kv.Key + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { fullPath = Path.Combine(kv.Value, path.Substring(kv.Key.Length + 1)); break; }
            }
            if (fullPath == null) fullPath = Path.Combine(Repository.ReportsFolder, path);
            if (!fullPath.EndsWith("." + Repository.SealReportFileExtension, StringComparison.OrdinalIgnoreCase)) fullPath += "." + Repository.SealReportFileExtension;
            return null;
        }

        /// <summary>
        /// Full path of an existing report from its path relative to a root (Reports or Personal). Returns an error or null.
        /// </summary>
        public string ResolveExistingReportPath(string path, out string fullPath)
        {
            fullPath = null;
            path = FileHelper.ConvertOSFilePath(RestoreJsonEscapes(path ?? ""));
            foreach (var kv in getRoots())
            {
                var candidate = path.StartsWith(kv.Key + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? Path.Combine(kv.Value, path.Substring(kv.Key.Length + 1)) : Path.Combine(kv.Value, path);
                if (!candidate.EndsWith("." + Repository.SealReportFileExtension, StringComparison.OrdinalIgnoreCase) && !File.Exists(candidate)) candidate += "." + Repository.SealReportFileExtension;
                if (File.Exists(candidate)) { fullPath = candidate; return null; }
            }
            return $"Error: report '{path}' not found. Use report_list to get the path of a report.";
        }

        #endregion

        #region Tools

        /// <summary>
        /// Creates or replaces a report from its complete XML (tool report_create_from_xml): all internal GUIDs are regenerated.
        /// </summary>
        public string CreateFromXml(string path, string xml, bool overwrite, bool noRecordLimit, bool renderPicture = false)
        {
            if (SecurityContext == null) return "Error: no security context available.";
            var error = ResolveNewReportPath(path, out string fullPath);
            if (error != null) return error;

            if (File.Exists(fullPath) && !overwrite) return $"Error: '{path}' already exists. Set overwrite=true to replace it.";
            if (!SecurityContext.HasFolderRight(Path.GetDirectoryName(fullPath), (int)FolderRight.Edit)) return $"Error: write access denied to '{path}'.";

            XDocument doc;
            try { doc = XDocument.Parse(xml); }
            catch (Exception ex) { return $"Error: {ex.Message}"; }

            var existingXml = overwrite && File.Exists(fullPath) ? File.ReadAllText(fullPath) : null;
            return Write(path, fullPath, doc, xml, existingXml, true, null, noRecordLimit, renderPicture, "Created");
        }

        /// <summary>
        /// Applies XPath operations to an existing report (tool report_patch_xml): the GUIDs of the report are kept, only the placeholders (and the GUIDs duplicated by an inserted fragment) are regenerated.
        /// </summary>
        public string Patch(string path, List<AIPatchOperation> operations, bool noRecordLimit, bool renderPicture = false)
        {
            if (SecurityContext == null) return "Error: no security context available.";
            var error = ResolveExistingReportPath(path, out string fullPath);
            if (error != null) return error;
            if (!SecurityContext.HasFolderRight(Path.GetDirectoryName(fullPath), (int)FolderRight.Edit)) return $"Error: write access denied to '{path}'.";

            var existingXml = File.ReadAllText(fullPath);
            XDocument doc;
            try { doc = XDocument.Parse(existingXml); }
            catch (Exception ex) { return $"Error: the saved report is not valid XML: {ex.Message}"; }

            var inserted = new List<XElement>();
            error = ApplyPatch(doc, operations, inserted);
            if (error != null) return error + " Nothing was saved: fix the operation and call report_patch_xml again (call report_get_xml to check the current XML).";

            return Write(path, fullPath, doc, ToXmlText(doc), existingXml, false, inserted, noRecordLimit, renderPicture, "Patched");
        }

        /// <summary>
        /// Parses the operations of a report_patch_xml call (JSON array of {op, xpath, value, xml, position})
        /// </summary>
        public static List<AIPatchOperation> ParseOperations(string json)
        {
            var result = new List<AIPatchOperation>();
            using (var document = JsonDocument.Parse(json))
            {
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object) root = root.TryGetProperty("operations", out var ops) ? ops : root;
                if (root.ValueKind != JsonValueKind.Array) throw new Exception("'operations' must be an array of {op, xpath, value, xml, position}.");
                foreach (var item in root.EnumerateArray())
                {
                    string get(string name) => item.TryGetProperty(name, out var value) ? (value.ValueKind == JsonValueKind.String ? value.GetString() : value.ValueKind == JsonValueKind.Null ? null : value.GetRawText()) : null;
                    result.Add(new AIPatchOperation() { Op = get("op"), XPath = get("xpath"), Value = get("value"), Xml = get("xml"), Position = get("position") });
                }
            }
            return result;
        }

        #endregion

        #region Patch

        static IEnumerable<XElement> parseFragment(string xml)
        {
            var root = XElement.Parse($"<_fragment xmlns:xsi=\"{XsiNamespace}\" xmlns:xsd=\"{XsdNamespace}\">{xml}</_fragment>");
            var result = root.Elements().ToList();
            if (result.Count == 0) throw new Exception("the 'xml' fragment contains no element");
            //Detached: an element having a parent is cloned when it is added, the elements returned must be the ones inserted
            foreach (var element in result) element.Remove();
            return result;
        }

        /// <summary>
        /// Applies the operations to the document: returns an error (nothing applied is kept by the caller) or null. The elements inserted are added to the list.
        /// </summary>
        public static string ApplyPatch(XDocument doc, List<AIPatchOperation> operations, List<XElement> inserted)
        {
            if (operations == null || operations.Count == 0) return "Error: no operation.";
            if (operations.Count > MaxPatchOperations) return $"Error: too many operations ({operations.Count}, maximum {MaxPatchOperations}): split the patch or use report_create_from_xml.";

            for (int i = 0; i < operations.Count; i++)
            {
                var op = operations[i];
                var label = $"Error: operation {i + 1} ({op.Op} '{op.XPath}'):";
                if (string.IsNullOrWhiteSpace(op.XPath)) return $"{label} 'xpath' is required.";
                List<object> targets;
                try
                {
                    var result = doc.XPathEvaluate(op.XPath);
                    if (result is IEnumerable<object> nodes) targets = nodes.ToList();
                    else return $"{label} the XPath must select elements or attributes (it returns the value '{result}').";
                }
                catch (XPathException ex) { return $"{label} invalid XPath: {ex.Message}"; }
                catch (Exception ex) { return $"{label} {ex.Message}"; }

                try
                {
                    switch ((op.Op ?? "").Trim().ToLowerInvariant())
                    {
                        case "set":
                            if (op.Xml != null)
                            {
                                if (targets.Count == 0) return $"{label} the XPath matches nothing.";
                                foreach (var target in targets)
                                {
                                    if (target is not XElement element || element.Parent == null) return $"{label} with 'xml', the XPath must select elements that are not the root (they are replaced by the fragment).";
                                    var fragment = parseFragment(op.Xml).ToList();
                                    element.ReplaceWith(fragment);
                                    inserted.AddRange(fragment);
                                }
                                break;
                            }
                            if (op.Value == null) return $"{label} 'value' (or 'xml' to replace the elements) is required.";
                            if (targets.Count == 0)
                            {
                                //Element not in the XML (default value): created in its parent
                                var match = Regex.Match(op.XPath.Trim(), @"^(.+)/([A-Za-z_][\w\-\.]*)$");
                                if (!match.Success) return $"{label} the XPath matches nothing.";
                                var parents = doc.XPathSelectElements(match.Groups[1].Value).ToList();
                                if (parents.Count == 0) return $"{label} the XPath matches nothing, nor its parent '{match.Groups[1].Value}'.";
                                foreach (var parent in parents) parent.Add(new XElement(match.Groups[2].Value, op.Value));
                                break;
                            }
                            foreach (var target in targets)
                            {
                                if (target is XAttribute attribute) attribute.Value = op.Value;
                                else if (target is XElement element)
                                {
                                    if (element.HasElements) return $"{label} the element <{element.Name.LocalName}> has child elements: set a child element, or use 'xml' to replace it, or 'remove' and 'insert'.";
                                    element.Value = op.Value;
                                }
                                else if (target is XText text) text.Value = op.Value;
                                else return $"{label} the XPath must select elements, attributes or texts.";
                            }
                            break;

                        case "insert":
                            if (string.IsNullOrWhiteSpace(op.Xml)) return $"{label} 'xml' is required.";
                            if (targets.Count == 0) return $"{label} the XPath matches nothing.";
                            var position = string.IsNullOrWhiteSpace(op.Position) ? "append" : op.Position.Trim().ToLowerInvariant();
                            if (position != "append" && position != "prepend" && position != "before" && position != "after") return $"{label} 'position' must be append, prepend, before or after.";
                            foreach (var target in targets)
                            {
                                if (target is not XElement element) return $"{label} the XPath must select elements.";
                                if ((position == "before" || position == "after") && element.Parent == null) return $"{label} cannot insert a sibling of the root element.";
                                var fragment = parseFragment(op.Xml).ToList();
                                if (position == "append") element.Add(fragment);
                                else if (position == "prepend") element.AddFirst(fragment);
                                else if (position == "before") element.AddBeforeSelf(fragment);
                                else element.AddAfterSelf(fragment);
                                inserted.AddRange(fragment);
                            }
                            break;

                        case "remove":
                            if (targets.Count == 0) return $"{label} the XPath matches nothing.";
                            foreach (var target in targets)
                            {
                                if (target is XElement element)
                                {
                                    if (element.Parent == null) return $"{label} the root element cannot be removed.";
                                    element.Remove();
                                }
                                else if (target is XAttribute attribute) attribute.Remove();
                                else if (target is XNode node) node.Remove();
                            }
                            break;

                        default:
                            return $"{label} 'op' must be set, insert or remove.";
                    }
                }
                catch (XmlException ex) { return $"{label} invalid 'xml' fragment: {ex.Message}"; }
                catch (Exception ex) { return $"{label} {ex.Message}"; }
            }
            if (doc.Root == null || doc.Root.Name.LocalName != "Report") return "Error: the root element must stay <Report>.";
            return null;
        }

        #endregion

        #region Validation

        /// <summary>
        /// Columns of a data source used by a report source: the columns of the data source and of the tables defined in the report source
        /// </summary>
        class SourceColumns
        {
            public MetaSource Source;
            public HashSet<string> ValidGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> GuidByName = new Dictionary<string, string>();
            public Dictionary<string, string> NameByGuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> GuidByColName = new Dictionary<string, string>();
            public HashSet<string> AmbiguousColNames = new HashSet<string>();
            public Dictionary<string, MetaColumn> ColumnByGuid = new Dictionary<string, MetaColumn>(StringComparer.OrdinalIgnoreCase);

            public void Add(string guid, string name, string displayName, MetaColumn column)
            {
                if (string.IsNullOrEmpty(guid)) return;
                ValidGuids.Add(guid);
                GuidByName[norm(name)] = guid;
                if (!string.IsNullOrEmpty(displayName)) GuidByName[norm(displayName)] = guid;
                NameByGuid[guid] = name ?? "";
                var colKey = stripCast(norm(name));
                if (GuidByColName.ContainsKey(colKey)) AmbiguousColNames.Add(colKey);
                else GuidByColName[colKey] = guid;
                if (column != null) ColumnByGuid[guid] = column;
            }
        }

        static string norm(string s) => (s ?? "").Replace("[", "").Replace("]", "").Trim().ToLowerInvariant();
        static string stripCast(string s) { var i = s.IndexOf("::"); return i < 0 ? s : s.Substring(0, i).Trim(); }
        static string text(XElement parent, string name) => parent?.Element(name) == null ? null : parent.Element(name).Value?.Trim();

        /// <summary>
        /// Returns the data source referenced by a report source among the sources the user can access: by the GUID of <c>&lt;MetaSourceGUID&gt;</c>,
        /// else by a unique source whose name is this value or the <c>&lt;Name&gt;</c> of the report source (case insensitive),
        /// else the only source of the user when <c>&lt;MetaSourceGUID&gt;</c> is empty. Returns null if no source or several sources match.
        /// </summary>
        /// <param name="metaSourceGuid">The value of &lt;MetaSourceGUID&gt;</param>
        /// <param name="reportSourceName">The &lt;Name&gt; of the report source</param>
        /// <param name="available">The data sources the user can access</param>
        public static MetaSource ResolveMetaSource(string metaSourceGuid, string reportSourceName, IList<MetaSource> available)
        {
            metaSourceGuid = metaSourceGuid?.Trim();
            if (!string.IsNullOrEmpty(metaSourceGuid))
            {
                var byGuid = available.FirstOrDefault(s => string.Equals(s.GUID, metaSourceGuid, StringComparison.OrdinalIgnoreCase));
                if (byGuid != null) return byGuid;
            }
            foreach (var name in new[] { metaSourceGuid, reportSourceName?.Trim() }.Where(n => !string.IsNullOrEmpty(n)))
            {
                var byName = available.Where(s => string.Equals(s.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (byName.Count == 1) return byName[0];
            }
            if (string.IsNullOrEmpty(metaSourceGuid) && available.Count == 1) return available[0];
            return null;
        }

        /// <summary>
        /// Error returned when the XML has no &lt;ReportSource&gt; element: the agent invented a structure (e.g. &lt;Model&gt;, &lt;DataItems&gt;), the expected tree is given
        /// </summary>
        public static string MissingReportSourceError(XDocument doc)
        {
            //Elements of the root that are not properties of a report
            var properties = new HashSet<string>(typeof(Report).GetProperties().Select(p => p.Name));
            var invented = doc.Root == null ? new List<string>() : doc.Root.Elements().Select(e => e.Name.LocalName).Where(n => !properties.Contains(n)).Distinct().Take(5).ToList();
            return "Error: the XML has no <Sources><ReportSource> element, it is not the XML of a Seal report" +
                (invented.Count > 0 ? " (" + string.Join(", ", invented.Select(n => $"<{n}>")) + " do not exist)" : "") +
                ". Never invent the structure: load the skill 'build-report-from-metadata' and start from its minimal example: " +
                "<Report> > <Sources><ReportSource> (<MetaSourceGUID> from datasource_list) > <Models><ReportModel> (<SourceGUID>, <Elements><ReportElement> with <MetaColumnGUID>) > <Views><ReportView>.";
        }

        /// <summary>
        /// Error returned when the data source of a report is not found: it lists the sources the user can access with their GUID, so the agent can fix the XML in one call
        /// </summary>
        public static string UnknownSourceError(string metaSourceGuid, IList<MetaSource> available)
        {
            const int max = 15;
            var list = string.Join(", ", available.Take(max).Select(s => $"'{s.Name}' ({s.GUID})"));
            if (available.Count > max) list += $", ... ({available.Count - max} more in datasource_list)";
            return $"Error: MetaSourceGUID '{metaSourceGuid}' does not match any data source you can access. " +
                (available.Count == 0 ? "You cannot access any data source." : $"Your data sources: {list}. Copy one of these GUIDs in <MetaSourceGUID>.");
        }

        /// <summary>
        /// Returns the XML text of a document with its declaration
        /// </summary>
        public static string ToXmlText(XDocument doc)
        {
            var sb = new StringBuilder();
            //The text is always saved in UTF-8, whatever the encoding declared in the XML received
            if (doc.Declaration != null) sb.Append(new XDeclaration(doc.Declaration.Version, "utf-8", doc.Declaration.Standalone)).Append("\r\n");
            sb.Append(doc.ToString());
            return sb.ToString();
        }

        /// <summary>
        /// Validates and completes the report XML in place: data sources, columns, joins, enumerated lists, restrictions, maps, record limit and internal GUIDs.
        /// Returns an error to send back to the agent, or null if the XML can be saved.
        /// </summary>
        /// <param name="doc">The report XML</param>
        /// <param name="existingXml">The XML of the report already saved (null for a new report)</param>
        /// <param name="regenerateAllGuids">True to regenerate all the internal GUIDs (complete XML), false to keep them and regenerate only the placeholders (patch)</param>
        /// <param name="inserted">For a patch, the elements inserted: their GUIDs already used in the report are regenerated</param>
        /// <param name="noRecordLimit">True to keep the models without record limit</param>
        /// <param name="warnings">Warnings to return with the result</param>
        /// <param name="limitedModels">Number of models limited to the default number of records</param>
        public string Validate(XDocument doc, string existingXml, bool regenerateAllGuids, List<XElement> inserted, bool noRecordLimit, List<string> warnings, out int limitedModels)
        {
            limitedModels = 0;
            var available = _tool != null ? _tool.GetAvailableSources().ToList() : Repository.Sources.ToList();

            //--- Data sources of the report: each <MetaSourceGUID> must be a source the user can access (Private Data Sources granted included)
            var reportSources = doc.Descendants("ReportSource").ToList();
            var sourceColumnsByReportSource = new Dictionary<XElement, SourceColumns>();
            foreach (var reportSource in reportSources)
            {
                var msGuid = text(reportSource, "MetaSourceGUID");
                var metaSource = ResolveMetaSource(msGuid, text(reportSource, "Name"), available);
                if (metaSource == null)
                {
                    //A source without any reference is ignored if another source of the report is valid
                    if (string.IsNullOrEmpty(msGuid) && reportSources.Count > 1) continue;
                    return UnknownSourceError(msGuid, available);
                }
                if (!string.Equals(metaSource.GUID, msGuid, StringComparison.OrdinalIgnoreCase))
                {
                    log($"Resolved MetaSourceGUID '{msGuid}' -> '{metaSource.GUID}' (source '{metaSource.Name}')");
                    if (reportSource.Element("MetaSourceGUID") != null) reportSource.Element("MetaSourceGUID").Value = metaSource.GUID;
                    else reportSource.Add(new XElement("MetaSourceGUID", metaSource.GUID));
                }
                var columns = new SourceColumns() { Source = metaSource };
                foreach (var table in metaSource.MetaData.Tables)
                    foreach (var col in table.Columns) columns.Add(col.GUID, col.Name, col.DisplayName, col);
                //Tables defined in the report source
                foreach (var col in reportSource.Elements("MetaData").Elements("Tables").Elements("MetaTable").Elements("Columns").Elements("MetaColumn"))
                    columns.Add(text(col, "GUID"), text(col, "Name"), text(col, "DisplayName"), null);
                sourceColumnsByReportSource[reportSource] = columns;
            }
            if (reportSources.Count == 0) return MissingReportSourceError(doc);
            if (sourceColumnsByReportSource.Count == 0)
            {
                var msGuid = doc.Descendants("MetaSourceGUID").Select(e => e.Value?.Trim()).FirstOrDefault(v => !string.IsNullOrEmpty(v));
                return UnknownSourceError(msGuid, available);
            }
            var defaultColumns = sourceColumnsByReportSource.Values.First();
            var columnsByInternalGuid = new Dictionary<string, SourceColumns>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in sourceColumnsByReportSource)
            {
                var guid = text(kv.Key, "GUID");
                if (!string.IsNullOrEmpty(guid)) columnsByInternalGuid[guid] = kv.Value;
            }
            //Columns of the source of a node: the source of its model, the source containing it, or the first source
            SourceColumns columnsOf(XElement node)
            {
                var model = node.AncestorsAndSelf("ReportModel").FirstOrDefault();
                var sourceGuid = model != null ? text(model, "SourceGUID") : null;
                if (!string.IsNullOrEmpty(sourceGuid) && columnsByInternalGuid.TryGetValue(sourceGuid, out var result)) return result;
                var reportSource = node.AncestorsAndSelf("ReportSource").FirstOrDefault();
                if (reportSource != null && sourceColumnsByReportSource.TryGetValue(reportSource, out result)) return result;
                return defaultColumns;
            }

            //--- Restrictions are editable criteria by default: a restriction without <Prompt> is prompted
            foreach (var rest in doc.Descendants("ReportRestriction").Where(r => r.Element("Prompt") == null || string.IsNullOrWhiteSpace(r.Element("Prompt").Value)))
            {
                if (rest.Element("Prompt") != null) rest.Element("Prompt").Value = "Prompt";
                else if (rest.Element("Name") != null) rest.Element("Name").AddAfterSelf(new XElement("Prompt", "Prompt"));
                else rest.Add(new XElement("Prompt", "Prompt"));
            }

            //--- Elements and restrictions already saved (element GUID -> MetaColumnGUID): when the designer changed their column, their <Name> may be stale; such a Name is corrected instead of being rejected
            var existingColByElement = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(existingXml))
            {
                try
                {
                    foreach (var e in XDocument.Parse(existingXml).Descendants().Where(x => x.Name.LocalName == "ReportElement" || x.Name.LocalName == "ReportRestriction"))
                    {
                        var eGuid = text(e, "GUID") ?? "";
                        var eCol = text(e, "MetaColumnGUID") ?? "";
                        if (eGuid != "" && eCol != "") existingColByElement[eGuid] = eCol;
                    }
                }
                catch { }
            }

            //--- Metadata column references (guard against fabricated GUIDs)
            var badRefs = new List<string>();
            var mismatchedRefs = new List<string>();
            foreach (var mc in doc.Descendants("MetaColumnGUID").ToList())
            {
                var columns = columnsOf(mc);
                var metaSource = columns.Source;
                var val = mc.Value == null ? "" : mc.Value.Trim();
                var refName = mc.Parent == null ? null : (string)mc.Parent.Element("Name");
                //Column of the own table of the model (SQL model): defined in the report, not in the source
                if (mc.Ancestors("ReportModel").Elements("Table").Elements("Columns").Elements("MetaColumn").Any(c => string.Equals(text(c, "GUID"), val, StringComparison.OrdinalIgnoreCase))) continue;
                if (!columns.ValidGuids.Contains(val))
                {
                    if (refName != null && columns.GuidByName.TryGetValue(norm(refName), out string realGuid))
                    {
                        log($"Resolved MetaColumnGUID for '{refName.Trim()}': '{val}' -> '{realGuid}'");
                        mc.Value = realGuid;
                        val = realGuid;
                    }
                    else
                    {
                        badRefs.Add((refName != null ? $"'{refName.Trim()}' (supplied GUID '{val}')" : $"GUID '{val}'") + (sourceColumnsByReportSource.Count > 1 ? $" in source '{metaSource.Name}'" : ""));
                        continue;
                    }
                }
                else if (!metaSource.IsNoSQL && !string.IsNullOrWhiteSpace(refName))
                {
                    //A valid GUID copied from another column: the element shows the wrong column under the expected title.
                    //Names are compared without their SQL cast suffix (e.g. 'fr.v_table.name::citext').
                    var nameKey = stripCast(norm(refName));
                    var guidColKey = stripCast(norm(columns.NameByGuid[val]));
                    var elementGuid = text(mc.Parent, "GUID") ?? "";
                    if (nameKey != guidColKey && elementGuid != "" && existingColByElement.TryGetValue(elementGuid, out string savedCol) && string.Equals(savedCol, val, StringComparison.OrdinalIgnoreCase))
                    {
                        //Same element with the same column as in the saved report: only its <Name> is stale
                        log($"Corrected stale Name '{refName.Trim()}' -> '{columns.NameByGuid[val]}'");
                        mc.Parent.Element("Name").Value = columns.NameByGuid[val];
                    }
                    else if (nameKey != guidColKey)
                    {
                        if (!columns.AmbiguousColNames.Contains(nameKey) && columns.GuidByColName.TryGetValue(nameKey, out string namedGuid))
                            mismatchedRefs.Add($"'{refName.Trim()}' has the MetaColumnGUID '{val}' of column '{columns.NameByGuid[val]}' (the GUID of '{refName.Trim()}' is '{namedGuid}')");
                        else if (nameKey.Contains('.') && guidColKey.Contains('.') && nameKey.Substring(0, nameKey.LastIndexOf('.')) == guidColKey.Substring(0, guidColKey.LastIndexOf('.')))
                            mismatchedRefs.Add($"'{refName.Trim()}' is not a column of the source, its MetaColumnGUID '{val}' is the one of column '{columns.NameByGuid[val]}' (check in which table the column really is)");
                    }
                }

                //NoSQL sources resolve each element/restriction in memory by matching its <Name> to a result-table column, whose name is the metadata column's raw
                //field name (e.g. 'year', 'transactions.amount'). A table-qualified name like 'transactions.year' matches nothing and the report fails.
                if (metaSource.IsNoSQL && mc.Parent != null && columns.NameByGuid.TryGetValue(val, out string rawName))
                {
                    var nameEl = mc.Parent.Element("Name");
                    if (nameEl == null) mc.Parent.AddFirst(new XElement("Name", rawName));
                    else if (nameEl.Value != rawName)
                    {
                        log($"NoSQL: corrected element Name '{nameEl.Value}' -> '{rawName}'");
                        nameEl.Value = rawName;
                    }
                }
            }
            if (badRefs.Count > 0)
            {
                var sourceNames = string.Join(", ", sourceColumnsByReportSource.Values.Select(i => "'" + i.Source.Name + "'").Distinct());
                return $"Error: these MetaColumnGUID values are not columns of source {sourceNames}: " + string.Join("; ", badRefs) +
                    ". Call datasource_get_detail and copy the exact column GUIDs - never invent or sequence GUIDs.";
            }
            if (mismatchedRefs.Count > 0)
            {
                return "Error: the <Name> and the <MetaColumnGUID> designate different columns: " + string.Join("; ", mismatchedRefs) +
                    $". Each element and restriction must use the GUID of its own column from datasource_get_detail. Fix the XML and call {ToolName} again.";
            }

            //--- Join overrides: a JoinGUID that is not a join of the source is silently ignored by the engine
            var badJoins = doc.Descendants("JoinOverride")
                .Select(jo => new { Guid = text(jo, "JoinGUID") ?? "", Source = columnsOf(jo).Source })
                .Where(j => !j.Source.MetaData.Joins.Any(i => string.Equals(i.GUID, j.Guid, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (badJoins.Count > 0)
            {
                return "Error: these JoinGUID values are not joins of source '" + badJoins.First().Source.Name + "': " + string.Join("; ", badJoins.Select(j => "'" + j.Guid + "'")) +
                    ". Call datasource_get_detail and copy the exact join GUID listed under '## Joins'.";
            }

            //--- Restrictions (guard against definitions the engine silently ignores): an enumerated restriction is applied only when its operator is Equal/NotEqual and
            //<EnumValues> is filled: a <Value1> or a text operator (Contains, StartsWith...) makes the engine treat it as "not filled" and skip it, so the report runs
            //UNFILTERED with no error. Such definitions are rejected so the caller can fix the XML.
            var restrictionErrors = new List<string>();
            var valueLessOperators = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "IsNull", "IsNotNull", "IsEmpty", "IsNotEmpty" };

            //Enumerated lists defined in the report itself (<ReportSource><MetaData><Enums><MetaEnum>), referenced by <EnumGUIDRE> (restriction) or <EnumGUIDEL> (element).
            //A column enum of the data source is inherited without reference.
            var reportEnumGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var re in doc.Descendants("ReportSource").Elements("MetaData").Elements("Enums").Elements("MetaEnum"))
            {
                var reGuid = text(re, "GUID") ?? "";
                var reName = text(re, "Name") ?? "";
                var reSql = text(re, "Sql") ?? "";
                var reDynamic = (text(re, "IsDynamic") ?? "").ToLowerInvariant() == "true";
                var reHasValues = re.Element("Values") != null && re.Element("Values").Elements("MetaEV").Any();
                if (string.IsNullOrEmpty(reGuid) || string.IsNullOrEmpty(reName)) { restrictionErrors.Add("a report enumerated list <MetaEnum> must have a <GUID> and a <Name>"); continue; }
                reportEnumGuids.Add(reGuid);
                if (reDynamic && string.IsNullOrEmpty(reSql)) { restrictionErrors.Add($"enumerated list '{reName}': a dynamic list (<IsDynamic>true</IsDynamic>) needs a <Sql> select statement"); continue; }
                if (!reDynamic && !reHasValues) { restrictionErrors.Add($"enumerated list '{reName}': a static list needs <Values><MetaEV><Id>…</Id><Val>…</Val></MetaEV></Values>, or set <IsDynamic>true</IsDynamic> with a <Sql>"); continue; }
                var source = columnsOf(re).Source;
                if (reDynamic && !source.IsNoSQL)
                {
                    //Check the SQL now: a failing list shows an empty prompt at execution
                    var check = MetaEnum.Create();
                    check.Name = reName;
                    check.IsDynamic = true;
                    check.Sql = reSql;
                    check.Source = source;
                    check.RefreshEnum();
                    if (!string.IsNullOrEmpty(check.Error)) restrictionErrors.Add($"enumerated list '{reName}': the <Sql> failed: {check.Error}");
                    else log($"Enumerated list '{reName}': {check.Values.Count} value(s) loaded");
                }
            }

            //'No enumerated list' choice of the Designer: CLEAR (ReportElement.kClearEnumGUID), or its label saved by older versions.
            //Not a reference to a list: the engine then uses the list of the column, if any (an element with CLEAR has none)
            bool isNoListValue(string v) => v == ReportElement.kClearEnumGUID || v == "<No Enumerated List>";

            foreach (var el in doc.Descendants("ReportElement").Where(e => !string.IsNullOrWhiteSpace(text(e, "EnumGUIDEL")) && !isNoListValue(text(e, "EnumGUIDEL"))))
            {
                var g = text(el, "EnumGUIDEL");
                if (!reportEnumGuids.Contains(g) && !columnsOf(el).Source.MetaData.Enums.Any(e => string.Equals(e.GUID, g, StringComparison.OrdinalIgnoreCase)))
                    restrictionErrors.Add($"element '{(string)el.Element("Name")}': <EnumGUIDEL> '{g}' matches no enumerated list of the report or of the data source");
            }

            foreach (var rest in doc.Descendants("ReportRestriction"))
            {
                var columns = columnsOf(rest);
                var colGuid = text(rest, "MetaColumnGUID");
                if (colGuid == null || !columns.ColumnByGuid.TryGetValue(colGuid, out MetaColumn rcol)) continue;
                var metaSource = columns.Source;

                var restName = !string.IsNullOrEmpty(text(rest, "Name")) ? text(rest, "Name") : rcol.Name;
                var restOp = text(rest, "Operator") ?? "Equal";
                var enumEls = rest.Element("EnumValues") == null ? new List<XElement>() : rest.Element("EnumValues").Elements("string").ToList();
                var hasVal1 = rest.Element("Value1") != null && !string.IsNullOrEmpty(rest.Element("Value1").Value);
                var prompted = rest.Element("Prompt") != null && rest.Element("Prompt").Value.Trim() != "None";

                //Enumerated list of the restriction: the report list referenced by <EnumGUIDRE> wins over the column list of the data source
                MetaEnum menum = null;
                var isEnum = false;
                var enumRef = text(rest, "EnumGUIDRE") ?? "";
                if (isNoListValue(enumRef)) enumRef = "";  //the restriction then uses the list of the column (ReportRestriction.EnumRE)
                if (!string.IsNullOrEmpty(enumRef))
                {
                    if (reportEnumGuids.Contains(enumRef)) isEnum = true;
                    else
                    {
                        menum = metaSource.MetaData.Enums.FirstOrDefault(e => string.Equals(e.GUID, enumRef, StringComparison.OrdinalIgnoreCase));
                        if (menum == null)
                        {
                            restrictionErrors.Add($"'{restName}': <EnumGUIDRE> '{enumRef}' matches no enumerated list: define it under <ReportSource><MetaData><Enums>");
                            continue;
                        }
                        isEnum = true;
                    }
                }
                else if (!string.IsNullOrEmpty(rcol.EnumGUID))
                {
                    menum = metaSource.MetaData.Enums.FirstOrDefault(e => e.GUID == rcol.EnumGUID);
                    isEnum = menum != null;
                }

                if (!isEnum)
                {
                    //<EnumValues> on a column without enumerated list are ignored: the prompt is a text box and the filter is never applied
                    if (enumEls.Count > 0)
                        restrictionErrors.Add($"'{restName}': the column has no enumerated list, so <EnumValues> is ignored (the prompt stays a text box and the filter is not applied). For a drop-down list, define an enumerated list in the report (<ReportSource><MetaData><Enums>) and reference it with <EnumGUIDRE>; otherwise use <Value1>");
                    continue;
                }

                if (valueLessOperators.Contains(restOp)) continue;

                if (restOp != "Equal" && restOp != "NotEqual") { restrictionErrors.Add($"'{restName}': operator '{restOp}' is invalid on an enumerated column (only Equal or NotEqual are supported)"); continue; }
                if (hasVal1 && enumEls.Count == 0) { restrictionErrors.Add($"'{restName}': <Value1> is ignored on an enumerated column, list the values as <EnumValues><string>value</string></EnumValues>"); continue; }
                if (enumEls.Count == 0 && !prompted) { restrictionErrors.Add($"'{restName}': static (not prompted) restriction has no <EnumValues>, it would be skipped at execution"); continue; }

                //EnumValues must contain the enum value ids: map display labels back to their id, and warn about values unknown to the enumerated list
                //(dynamic lists may be stale, so an unknown value is not a hard error).
                if (enumEls.Count > 0 && menum != null && menum.Values.Count > 0)
                {
                    foreach (var vEl in enumEls)
                    {
                        var v = vEl.Value;
                        if (menum.Values.Any(ev => ev.Id == v)) continue;
                        var byLabel = menum.Values.FirstOrDefault(ev => (!string.IsNullOrEmpty(ev.Val) && ev.Val == v) || ev.DisplayValue == v);
                        if (byLabel != null)
                        {
                            log($"Restriction '{restName}': mapped enum label '{v}' -> id '{byLabel.Id}'");
                            vEl.Value = byLabel.Id;
                            continue;
                        }
                        //Partial label, as for the criteria of an execution
                        var partial = PreferWholeWord(menum.Values.Where(ev => (ev.DisplayValue ?? "").Contains(v, StringComparison.OrdinalIgnoreCase)).ToList(), ev => ev.DisplayValue, v);
                        if (partial.Count == 1)
                        {
                            log($"Restriction '{restName}': mapped partial enum label '{v}' -> id '{partial[0].Id}'");
                            vEl.Value = partial[0].Id;
                        }
                        else if (partial.Count > 1) warnings.Add($"'{restName}': value '{v}' is ambiguous in the enumerated list '{menum.Name}', it matches: {string.Join(", ", partial.Take(20).Select(ev => $"'{ev.DisplayValue}' (id {ev.Id})"))}{(partial.Count > 20 ? ", ..." : "")}. Choose one and fix the report");
                        else warnings.Add($"'{restName}': value '{v}' is not in the enumerated list '{menum.Name}' (the filter may match nothing). Verify the values with database_get_sample_values and fix the report if they are wrong");
                    }
                }
            }

            //A restriction defined in <Restrictions>/<AggregateRestrictions> but not referenced in the model's <Restriction>/<AggregateRestriction> expression is silently inactive.
            foreach (var model in doc.Descendants("ReportModel"))
            {
                foreach (var pair in new[] { new[] { "Restriction", "Restrictions" }, new[] { "AggregateRestriction", "AggregateRestrictions" } })
                {
                    var exprText = model.Element(pair[0]) == null ? "" : model.Element(pair[0]).Value;
                    var defs = model.Element(pair[1]) == null ? new List<XElement>() : model.Element(pair[1]).Elements("ReportRestriction").ToList();
                    foreach (var rest in defs)
                    {
                        var g = text(rest, "GUID");
                        if (string.IsNullOrEmpty(g) || exprText.Contains("[" + g + "]")) continue;
                        var n = text(rest, "Name") ?? g;
                        restrictionErrors.Add($"'{n}': defined in <{pair[1]}> but not referenced in the <{pair[0]}> expression, it would be inactive - add [{g}] to the expression or remove the restriction");
                    }
                }
            }

            if (restrictionErrors.Count > 0)
            {
                return "Error: invalid restriction definition(s): " + string.Join("; ", restrictionErrors) +
                    ". Enumerated columns accept only Equal/NotEqual with <EnumValues><string>value</string></EnumValues>" +
                    $" (a <Value1> or another operator is silently ignored at execution). Fix the XML and call {ToolName} again.";
            }

            //--- A Map view needs a latitude and a longitude column: set by the map_latitude/map_longitude parameters, or found from the element names.
            var mapErrors = new List<string>();
            foreach (var mapView in doc.Descendants("ReportView").Where(v => (string)v.Element("TemplateName") == "Map"))
            {
                string mapParam(string n) => mapView.Element("Parameters")?.Elements("Parameter").Where(p => (string)p.Element("Name") == n).Select(p => (string)p.Element("Value")).FirstOrDefault();
                var elementNames = doc.Descendants("ReportElement").SelectMany(e =>
                {
                    var colGuid = text(e, "MetaColumnGUID");
                    var columns = columnsOf(e);
                    return new[] { (string)e.Element("DisplayName"), (string)e.Element("Name"), colGuid != null && columns.ColumnByGuid.ContainsKey(colGuid) ? columns.ColumnByGuid[colGuid].DisplayName : null };
                }).Where(n => !string.IsNullOrEmpty(n)).ToList();
                foreach (var coord in new[] { "latitude", "longitude" })
                {
                    if (!string.IsNullOrEmpty(mapParam("map_" + coord))) continue;
                    if (!elementNames.Any(n => n.ToLowerInvariant().Contains(coord)))
                        mapErrors.Add($"the Map view needs a {coord} column: add it as a Row element (its name must contain '{coord}', or set the 'map_{coord}' parameter to its display name). If the source has no coordinates, do not add a Map view and tell the user that a map is not possible");
                }
            }
            if (mapErrors.Count > 0) return "Error: " + string.Join("; ", mapErrors.Distinct()) + ".";

            //--- Default record limit of the reports written by the AI agent: a model without a positive limit gets the default, unless the user explicitly asked for no limit.
            //A model already saved without limit keeps it (a later patch or overwrite without no_record_limit must not limit it again).
            if (!noRecordLimit)
            {
                var unlimitedModels = UnlimitedModelGuids(existingXml);
                foreach (var model in doc.Descendants("ReportModel"))
                {
                    var maxEl = model.Element("MaxNumberOfRecords");
                    if (maxEl != null && int.TryParse(maxEl.Value.Trim(), out int maxVal) && maxVal > 0) continue;
                    if (unlimitedModels.Contains(text(model, "GUID") ?? "")) continue;
                    if (maxEl != null) maxEl.Value = DefaultMaxNumberOfRecords.ToString();
                    else
                    {
                        var anchor = model.Element("Alias") ?? model.Element("SourceGUID") ?? model.Element("Name") ?? model.Element("GUID");
                        if (anchor != null) anchor.AddAfterSelf(new XElement("MaxNumberOfRecords", DefaultMaxNumberOfRecords));
                        else model.AddFirst(new XElement("MaxNumberOfRecords", DefaultMaxNumberOfRecords));
                    }
                    limitedModels++;
                }
            }

            //--- Colors and color mappings of the views saved in their canonical form (as checked by the code level)
            foreach (var parameter in doc.Descendants("ReportView").Elements("Parameters").Elements("Parameter").Concat(doc.Descendants("ReportOutput").Elements("ViewParameters").Elements("OutputParameter")))
            {
                var name = text(parameter, "Name") ?? "";
                var value = text(parameter, "Value");
                if (string.IsNullOrEmpty(value) || !(name.EndsWith("_colors") || name.EndsWith("_color_mappings"))) continue;
                if (ReportCodeGuard.CheckRawParameter(name, value, SecurityContext, out string canonical) == null && canonical != value) parameter.Element("Value").Value = canonical;
            }

            //--- Formats given without the standard format 'Custom': they would be ignored (before the GUIDs are regenerated: compared with the saved report)
            ApplyCustomFormats(doc, existingXml, (node, guid) => columnsOf(node).ColumnByGuid.TryGetValue(guid, out var column) ? column.Type : ColumnType.Default);

            //--- Internal GUIDs
            RegenerateGuids(doc, regenerateAllGuids, inserted);

            //--- Internal references: a view pointing to no model (e.g. real GUIDs mixed with placeholders) loses its model and the report shows nothing
            var modelGuids = doc.Descendants("ReportModel").Select(m => text(m, "GUID")).Where(g => !string.IsNullOrEmpty(g)).ToList();
            var sourceGuids = doc.Descendants("ReportSource").Select(s => text(s, "GUID")).Where(g => !string.IsNullOrEmpty(g)).ToList();
            var refErrors = new List<string>();
            foreach (var view in doc.Descendants("ReportView").Where(v => !string.IsNullOrWhiteSpace(text(v, "ModelGUID"))))
                if (!modelGuids.Contains(text(view, "ModelGUID"))) refErrors.Add($"view '{(string)view.Element("Name")}' has a <ModelGUID> that is the <GUID> of no <ReportModel>");
            foreach (var model in doc.Descendants("ReportModel").Where(m => !string.IsNullOrWhiteSpace(text(m, "SourceGUID"))))
                if (!sourceGuids.Contains(text(model, "SourceGUID"))) refErrors.Add($"model '{(string)model.Element("Name")}' has a <SourceGUID> that is the <GUID> of no <ReportSource>");
            var viewGuids = doc.Descendants("ReportView").Select(v => text(v, "GUID")).Where(g => !string.IsNullOrEmpty(g)).ToList();
            var rootViewGuid = text(doc.Root, "ViewGUID");
            if (!string.IsNullOrEmpty(rootViewGuid) && !viewGuids.Contains(rootViewGuid)) refErrors.Add("the report <ViewGUID> is the <GUID> of no <ReportView>");
            if (refErrors.Count > 0)
            {
                return "Error: broken internal references: " + string.Join("; ", refErrors) +
                    $". Each <ModelGUID> must be the exact <GUID> of a <ReportModel> and each <SourceGUID> the <GUID> of a <ReportSource> of the same XML: use either the real GUIDs everywhere (as returned by report_get_xml) or short placeholders everywhere, never a mix. Fix the XML and call {ToolName} again.";
            }
            return null;
        }

        /// <summary>
        /// A &lt;Format&gt; is replaced by the default format when the report is loaded, unless the standard format is 'Custom' (or by the standard format
        /// if there is one): the format written by the agent would be ignored without any error. Sets the standard format to 'Custom' for the elements
        /// and the columns whose format is new or modified. The formats already saved are kept as is: they may be the default format serialized by Seal.
        /// </summary>
        /// <param name="doc">The report XML</param>
        /// <param name="existingXml">The XML of the report already saved (null for a new report)</param>
        /// <param name="sourceColumnType">Type of a column of the data source, from a node of the report and the GUID of the column</param>
        public static void ApplyCustomFormats(XDocument doc, string existingXml, Func<XElement, string, ColumnType> sourceColumnType)
        {
            var existing = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(existingXml))
            {
                try
                {
                    foreach (var e in XDocument.Parse(existingXml).Descendants().Where(i => i.Name.LocalName == "ReportElement" || i.Name.LocalName == "MetaColumn"))
                        if (!string.IsNullOrEmpty(text(e, "GUID"))) existing[e.Name.LocalName + text(e, "GUID")] = e;
                }
                catch { } //The saved report is not readable: all the formats are new
            }

            ColumnType ownType(XElement e)
            {
                foreach (var name in new[] { "Type", "TypeEd" })
                    if (Enum.TryParse(text(e, name), out ColumnType type) && type != ColumnType.Default) return type;
                return ColumnType.Default;
            }

            foreach (var node in doc.Descendants().Where(i => i.Name.LocalName == "ReportElement" || i.Name.LocalName == "MetaColumn").ToList())
            {
                var format = text(node, "Format");
                if (string.IsNullOrEmpty(format)) continue;
                existing.TryGetValue(node.Name.LocalName + text(node, "GUID"), out var saved);
                if (saved != null && text(saved, "Format") == format) continue;

                var type = ownType(node);
                if (node.Name.LocalName == "ReportElement")
                {
                    var aggregate = text(node, "AggregateFunction");
                    if (text(node, "PivotPosition") == "Data" && (aggregate == "Count" || aggregate == "CountDistinct")) type = ColumnType.Numeric;
                    else if (type == ColumnType.Default)
                    {
                        //Column of the own table of the model (SQL model) or of a table of the report, else column of the data source
                        var guid = text(node, "MetaColumnGUID") ?? "";
                        var column = doc.Descendants("MetaColumn").FirstOrDefault(i => string.Equals(text(i, "GUID"), guid, StringComparison.OrdinalIgnoreCase));
                        type = column != null ? ownType(column) : sourceColumnType(node, guid);
                    }
                }
                var standardName = type == ColumnType.Numeric ? "NumericStandardFormat" : type == ColumnType.DateTime ? "DateTimeStandardFormat" : null;
                if (standardName == null) continue;

                var standard = text(node, standardName);
                if (string.IsNullOrEmpty(standard)) standard = "Default";
                if (standard == "Custom") continue;
                //A standard format given with the format is kept, it was chosen too
                var savedStandard = saved != null ? text(saved, standardName) : null;
                if (standard != "Default" && standard != savedStandard) continue;
                if (node.Element(standardName) != null) node.Element(standardName).Value = "Custom";
                else node.Element("Format").AddBeforeSelf(new XElement(standardName, "Custom"));
            }
        }

        /// <summary>
        /// Enumerated lists of the report defined from a column of the data source (<c>&lt;MetaEnum&gt;&lt;FromColumnGUID&gt;</c>): the list becomes dynamic with the SQL
        /// of <see cref="MetaSource.GetEnumSqlFromColumn"/>, added to <paramref name="generatedSql"/> (accepted by the code level check as it is not written by the agent).
        /// Returns an error or null.
        /// </summary>
        public string ResolveEnumsFromColumns(XDocument doc, List<string> generatedSql)
        {
            var available = _tool != null ? _tool.GetAvailableSources().ToList() : Repository.Sources.ToList();
            foreach (var menum in doc.Descendants("ReportSource").Elements("MetaData").Elements("Enums").Elements("MetaEnum").Where(e => e.Element("FromColumnGUID") != null).ToList())
            {
                var enumName = text(menum, "Name") ?? "";
                var columnGuid = text(menum, "FromColumnGUID") ?? "";
                var reportSource = menum.Ancestors("ReportSource").First();
                var msGuid = text(reportSource, "MetaSourceGUID");
                var source = ResolveMetaSource(msGuid, text(reportSource, "Name"), available);
                if (source == null) return $"Error: enumerated list '{enumName}': " + UnknownSourceError(msGuid, available).Substring("Error: ".Length);
                if (source.IsNoSQL) return $"Error: enumerated list '{enumName}': <FromColumnGUID> is not supported on the NoSQL source '{source.Name}', define a static list with <Values><MetaEV><Id>…</Id><Val>…</Val></MetaEV></Values> (values from database_get_sample_values).";
                var column = source.MetaData.Tables.SelectMany(t => t.Columns).FirstOrDefault(c => string.Equals(c.GUID, columnGuid, StringComparison.OrdinalIgnoreCase));
                if (column == null || column.MetaTable == null) return $"Error: enumerated list '{enumName}': <FromColumnGUID> '{columnGuid}' is not a column of source '{source.Name}'. Copy the exact column GUID from datasource_get_detail.";

                var sql = MetaSource.GetEnumSqlFromColumn(column);
                menum.Element("FromColumnGUID").Remove();
                menum.Elements("IsDynamic").Remove();
                menum.Elements("Sql").Remove();
                var anchor = menum.Element("Name") ?? menum.Element("GUID");
                var elements = new[] { new XElement("IsDynamic", "true"), new XElement("Sql", sql) };
                if (anchor != null) anchor.AddAfterSelf(elements);
                else menum.AddFirst(elements);
                generatedSql.Add(sql);
                log($"Enumerated list '{enumName}': values of the column '{column.Name}'");
            }
            return null;
        }

        /// <summary>
        /// Returns the GUIDs of the models saved without record limit (MaxNumberOfRecords absent or not positive) in the XML of an existing report.
        /// </summary>
        public static HashSet<string> UnlimitedModelGuids(string existingXml)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(existingXml)) return result;
            try
            {
                foreach (var model in XDocument.Parse(existingXml).Descendants("ReportModel"))
                {
                    var guid = text(model, "GUID");
                    if (string.IsNullOrEmpty(guid)) continue;
                    var max = text(model, "MaxNumberOfRecords");
                    if (max == null || !int.TryParse(max, out int maxVal) || maxVal <= 0) result.Add(guid);
                }
            }
            catch { }
            return result;
        }

        static bool isGuid(string value) => Guid.TryParse(value, out _);

        /// <summary>
        /// Regenerates the internal GUIDs (the <c>&lt;GUID&gt;</c> elements) and their references (elements ending with GUID, items of a list ending with GUIDs,
        /// [GUID] tokens of the restriction expressions). The references to the data sources (MetaSourceGUID, the columns of a data source...) are not in the report and are kept.
        /// </summary>
        /// <param name="doc">The report XML</param>
        /// <param name="all">True to regenerate all the internal GUIDs, false to regenerate only the placeholders (values that are not GUIDs) and the GUIDs of the inserted elements already used in the report</param>
        /// <param name="inserted">Elements inserted by a patch</param>
        public static void RegenerateGuids(XDocument doc, bool all, List<XElement> inserted)
        {
            var guidMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var definitions = doc.Descendants("GUID").Where(e => !e.HasElements && e.Parent != null && !e.Parent.Name.LocalName.EndsWith("GUIDs")).ToList();
            foreach (var el in definitions)
            {
                var val = el.Value?.Trim();
                if (string.IsNullOrEmpty(val) || guidMap.ContainsKey(val)) continue;
                if (all || !isGuid(val)) guidMap[val] = Guid.NewGuid().ToString();
            }

            //Patch: a GUID of an inserted element (e.g. copied from a sibling) that is also defined outside the inserted element gets a new value, its references in the inserted element follow
            var localMaps = new List<(XElement, Dictionary<string, string>)>();
            if (!all && inserted != null)
            {
                foreach (var fragment in inserted.Where(i => i.Document == doc))
                {
                    var fragmentDefinitions = fragment.DescendantsAndSelf("GUID").Where(e => definitions.Contains(e)).ToList();
                    var localMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var el in fragmentDefinitions)
                    {
                        var val = el.Value?.Trim();
                        if (string.IsNullOrEmpty(val) || guidMap.ContainsKey(val) || localMap.ContainsKey(val)) continue;
                        if (definitions.Any(d => !fragmentDefinitions.Contains(d) && string.Equals(d.Value?.Trim(), val, StringComparison.OrdinalIgnoreCase))) localMap[val] = Guid.NewGuid().ToString();
                    }
                    if (localMap.Count > 0) localMaps.Add((fragment, localMap));
                }
            }
            if (guidMap.Count == 0 && localMaps.Count == 0) return;

            void remap(IEnumerable<XElement> elements, Dictionary<string, string> map)
            {
                foreach (var el in elements.ToList())
                {
                    if (el.HasElements) continue;
                    var name = el.Name.LocalName;
                    var val = el.Value?.Trim();
                    if (string.IsNullOrEmpty(val)) continue;
                    if (name == "Restriction" || name == "AggregateRestriction")
                    {
                        el.Value = Regex.Replace(el.Value, @"\[([^\]]+)\]", m => map.TryGetValue(m.Groups[1].Value, out string rep) ? "[" + rep + "]" : m.Value);
                        continue;
                    }
                    //EnumGUIDEL (element) and EnumGUIDRE (restriction) reference an enumerated list of the report: their names do not end with GUID
                    var isReference = name.EndsWith("GUID") || name == "EnumGUIDEL" || name == "EnumGUIDRE" || (el.Parent != null && el.Parent.Name.LocalName.EndsWith("GUIDs"));
                    //The sources are external, '1' is the connection of the data source
                    if (!isReference || name == "MetaSourceGUID" || (name == "ConnectionGUID" && val == ReportSource.DefaultRepositoryConnectionGUID)) continue;
                    if (map.TryGetValue(val, out string newValue)) el.Value = newValue;
                }
            }

            foreach (var (fragment, localMap) in localMaps) remap(fragment.DescendantsAndSelf(), localMap);
            if (guidMap.Count > 0) remap(doc.Descendants(), guidMap);
        }

        #endregion

        #region Write and test

        /// <summary>
        /// Checks the code level, validates, saves the report, then executes it and renders its views. Returns the result for the agent.
        /// </summary>
        string Write(string path, string fullPath, XDocument doc, string xml, string existingXml, bool regenerateAllGuids, List<XElement> inserted, bool noRecordLimit, bool renderPicture, string action)
        {
            try
            {
                //--- Enumerated lists built from a column (<FromColumnGUID>): their SQL is generated here, so it is accepted at any level
                var generatedSql = new List<string>();
                var enumError = ResolveEnumsFromColumns(doc, generatedSql);
                if (enumError != null) return enumError;
                if (generatedSql.Count > 0) xml = ToXmlText(doc);

                //--- Report code level (SQL, Razor scripts) of the user and the agent: checked before any save or SQL execution.
                //Content of the report already saved is kept as is, only new or modified content is checked
                if (_tool != null)
                {
                    var codeError = _tool.CheckReportCode(xml, existingXml, fullPath, generatedSql);
                    if (codeError != null) return codeError;
                }

                var warnings = new List<string>();
                var error = Validate(doc, existingXml, regenerateAllGuids, inserted, noRecordLimit, warnings, out int limitedModels);
                if (error != null) return error;

                //--- The report must deserialize (e.g. a label in an enumerated element): never save a file that does not load
                var text = ToXmlText(doc);
                error = CheckDeserialization(text);
                if (error != null) return error;
                //--- An element unknown at its place is silently dropped when the report is loaded (e.g. a ReportRestriction inserted in
                //<Elements>): refused, the agent would announce a change that does not exist. Only the new ones: a report already saved keeps its own.
                error = CheckUnknownElements(text, existingXml);
                if (error != null) return error;

                var dir = Path.GetDirectoryName(fullPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(fullPath, text, Encoding.UTF8);

                var result = new StringBuilder($"{action}: {path}");
                if (limitedModels > 0) result.Append($"\r\nNote: the result is limited to {DefaultMaxNumberOfRecords} records (default limit of the reports created by the AI agent, <MaxNumberOfRecords>). Mention it to the user.");
                if (warnings.Count > 0) result.Append("\r\nWarning: " + string.Join("; ", warnings) + ".");
                result.Append("\r\n" + TestReport(fullPath, renderPicture));
                result.Append("\r\nReport these test results to the user (row count; an error or a warning to fix first) and compare the row count with any figure already given in the conversation: explain a difference before concluding.");
                return result.ToString();
            }
            catch (Exception ex) { return $"Error: {ex.Message}"; }
        }

        /// <summary>
        /// Deserializes the report XML as Report.LoadFromFile does: returns the cause and the line in error, or null if the report can be read.
        /// </summary>
        public static string CheckDeserialization(string xml)
        {
            try
            {
                using var reader = new StringReader(xml);
                using var xr = XmlReader.Create(reader);
                new System.Xml.Serialization.XmlSerializer(typeof(Report)).Deserialize(xr);
                return null;
            }
            catch (Exception ex)
            {
                var cause = ex.InnerException ?? ex;
                while (cause.InnerException != null) cause = cause.InnerException;
                var line = "";
                var match = Regex.Match(ex.Message, @"\((\d+), (\d+)\)");
                if (match.Success)
                {
                    var lines = xml.Split('\n');
                    var index = int.Parse(match.Groups[1].Value) - 1;
                    if (index >= 0 && index < lines.Length) line = $" at '{lines[index].Trim()}'";
                }
                return $"Error: the report XML cannot be read{line}: {cause.Message} Check the type and the allowed values of the element with seal_describe_class. The report is not saved: fix the XML and save it again.";
            }
        }

        /// <summary>
        /// Elements of the report XML that the deserializer does not know at their place (not a property of the class of their parent): Seal ignores them
        /// when the report is loaded. Key: path of the element (names of its ancestors and its name, without index), value: class of the parent.
        /// </summary>
        public static Dictionary<string, string> GetUnknownElements(string xml)
        {
            var result = new Dictionary<string, string>();
            if (string.IsNullOrWhiteSpace(xml)) return result;
            try
            {
                //the element given by the event is detached from its parent and the event gives the position of its end: its place is the last
                //element of the same name starting before this position with as many descendants
                var all = XDocument.Parse(xml, LoadOptions.SetLineInfo).Descendants().ToList();
                var serializer = new System.Xml.Serialization.XmlSerializer(typeof(Report));
                serializer.UnknownElement += (sender, e) =>
                {
                    var count = e.Element.SelectNodes("descendant::*").Count;
                    var element = all.LastOrDefault(i => i.Name.LocalName == e.Element.LocalName && i.Descendants().Count() == count
                        && (((IXmlLineInfo)i).LineNumber < e.LineNumber || (((IXmlLineInfo)i).LineNumber == e.LineNumber && ((IXmlLineInfo)i).LinePosition <= e.LinePosition)));
                    var names = element != null ? element.AncestorsAndSelf().Reverse().Select(i => i.Name.LocalName).ToList() : new List<string>() { e.Element.LocalName };
                    var key = "/" + string.Join("/", names);
                    //class of the parent object, or the name of the parent element for a list (<Elements>, <Views>...)
                    var parent = e.ObjectBeingDeserialized != null && !(e.ObjectBeingDeserialized is System.Collections.IList) ? e.ObjectBeingDeserialized.GetType().Name
                        : element?.Parent != null ? "<" + element.Parent.Name.LocalName + ">" : "";
                    if (!result.ContainsKey(key)) result.Add(key, parent);
                };
                using var reader = new StringReader(xml);
                using var xr = XmlReader.Create(reader);
                serializer.Deserialize(xr);
            }
            catch { }
            return result;
        }

        /// <summary>
        /// Elements of the objects of a report: refused when Seal would ignore them at their place
        /// </summary>
        static readonly HashSet<string> ReportObjectElements = new HashSet<string>() { "ReportRestriction", "ReportElement", "ReportView", "ReportModel", "ReportTask", "ReportOutput", "ReportSchedule", "ReportSource", "Parameter", "OutputParameter" };

        /// <summary>
        /// Error when the report XML has elements unknown at their place that the report already saved did not have (they would be lost at the loading), null otherwise.
        /// </summary>
        public static string CheckUnknownElements(string xml, string existingXml)
        {
            var existing = GetUnknownElements(existingXml);
            //Only the objects of a report (restriction, element, view, model, task, output, schedule, source, parameter): losing one loses a filter,
            //a column or a view. The obsolete properties of old reports (BuildTimeout, JoinHashcode, CurrentViewGUID, SerieSortType, CategoryFolder...:
            //85 reports of 952 in 11/2026) are harmless and kept when an agent copies such a report.
            var unknown = GetUnknownElements(xml).Where(i => !existing.ContainsKey(i.Key) && ReportObjectElements.Contains(i.Key.Substring(i.Key.LastIndexOf('/') + 1))).ToList();
            if (unknown.Count == 0) return null;
            var parts = unknown.Take(5).Select(i =>
            {
                var name = i.Key.Substring(i.Key.LastIndexOf('/') + 1);
                var parent = i.Key.Substring(0, i.Key.LastIndexOf('/'));
                var hint = name switch
                {
                    "ReportRestriction" => "a restriction goes in /Report/Models/ReportModel/Restrictions, and its GUID in brackets in <Restriction> of the model (e.g. [GUID], several joined by AND)",
                    "ReportElement" => "an element goes in /Report/Models/ReportModel/Elements",
                    "ReportView" => "a view goes in the <Views> of its parent view",
                    "Parameter" => "a parameter goes in the <Parameters> of its view",
                    "ReportModel" => "a model goes in /Report/Models",
                    _ => $"check the properties of {i.Value.Trim('<', '>')} with seal_describe_class"
                };
                return $"<{name}> in {parent} (not allowed in {i.Value}: {hint})";
            });
            return $"Error: Seal ignores these elements at their place, they would be lost when the report is loaded: {string.Join("; ", parts)}. The report is not saved: move them and save it again.";
        }

        static void viewTree(StringBuilder sb, ReportView view, int level)
        {
            sb.Append($"\r\n{new string(' ', 2 * level)}- '{view.Name}' [{view.TemplateName}]" + (view.Model != null ? $" model '{view.Model.Name}'" : ""));
            foreach (var child in view.Views.OrderBy(i => i.SortOrder)) viewTree(sb, child, level + 1);
        }

        /// <summary>
        /// Chart views whose model has no Data element with a serie of the chart engine: such a chart renders empty without any error.
        /// </summary>
        public static List<string> EmptyCharts(Report report)
        {
            var result = new List<string>();
            foreach (var view in report.Views) emptyCharts(view, null, result);
            return result;
        }

        static void emptyCharts(ReportView view, ReportModel model, List<string> result)
        {
            if (view.TemplateName == ReportViewTemplate.ModelName && view.Model != null) model = view.Model;
            if (model != null)
            {
                var chart = chartEngine(view.TemplateName);
                if (chart != null && !model.Elements.Exists(i => i.PivotPosition == PivotPosition.Data && chart.Value.isSerie(i)))
                    result.Add($"'{view.Name}' [{view.TemplateName}] of model '{model.Name}' (no Data element with a <{chart.Value.serie}>)");
            }
            foreach (var child in view.Views) emptyCharts(child, model, result);
        }

        /// <summary>
        /// For a chart view template: the XML element of the serie of its engine, the test of this serie on an element and the parameter of the title of its secondary Y axis; null for another template
        /// </summary>
        static (string serie, Func<ReportElement, bool> isSerie, string y2Title)? chartEngine(string templateName)
        {
            if (templateName == ReportViewTemplate.ChartJSName) return ("ChartJSSerie", i => i.ChartJSSerie != ChartJSSerieDefinition.None, "chartjs_yaxis2_title");
            if (templateName == ReportViewTemplate.ChartEChartsName) return ("EChartsSerie", i => i.EChartsSerie != EChartsSerieDefinition.None, "echarts_yaxis2_title");
            if (templateName == ReportViewTemplate.ChartPlotlyName) return ("PlotlySerie", i => i.PlotlySerie != PlotlySerieDefinition.None, "plotly_yaxis2_title");
            if (templateName == ReportViewTemplate.ChartScottplotName) return ("ScottPlotSerie", i => i.ScottPlotSerie != ScottPlotSerieDefinition.None, "chartsp_yaxis2_label");
            return null;
        }

        /// <summary>
        /// Chart wiring errors that render without any error: a SerieDefinition on a Data element (ignored, only Row and Column elements make the X axis and the splitters),
        /// a chart whose model has dimensions but no Axis (only the first row is drawn), a secondary Y axis title without any serie on the secondary axis.
        /// </summary>
        public static List<string> ChartWiring(Report report)
        {
            var result = new List<string>();
            foreach (var model in report.Models)
            {
                foreach (var element in model.Elements.Where(i => i.PivotPosition == PivotPosition.Data && (i.SerieDefinition == SerieDefinition.Axis || i.SerieDefinition == SerieDefinition.Splitter || i.SerieDefinition == SerieDefinition.SplitterBoth)))
                    result.Add($"'{element.Name}' of model '{model.Name}' is a Data element: its <SerieDefinition>{element.SerieDefinition}</SerieDefinition> is ignored (Axis and Splitter apply only to Row or Column elements), remove it");
            }
            foreach (var view in report.Views) chartWiring(view, null, result);
            return result;
        }

        static void chartWiring(ReportView view, ReportModel model, List<string> result)
        {
            if (view.TemplateName == ReportViewTemplate.ModelName && view.Model != null) model = view.Model;
            var chart = chartEngine(view.TemplateName);
            if (model != null && chart != null)
            {
                var series = model.Elements.Where(i => i.PivotPosition == PivotPosition.Data && chart.Value.isSerie(i)).ToList();
                var dimensions = model.Elements.Where(i => i.PivotPosition == PivotPosition.Row || i.PivotPosition == PivotPosition.Column).ToList();
                var name = $"'{view.Name}' [{view.TemplateName}] of model '{model.Name}'";
                //Without Axis, the chart draws only the first row with the measure names as labels: wrong as soon as the model has dimensions
                if (series.Count > 0 && dimensions.Count > 0 && !dimensions.Exists(i => i.SerieDefinition == SerieDefinition.Axis))
                    result.Add($"{name} has no X axis: only the first row is drawn. Set <SerieDefinition>Axis</SerieDefinition> on the Row element of the axis (e.g. '{dimensions[0].Name}')");
                if (series.Count > 0 && !string.IsNullOrEmpty(view.GetValue(chart.Value.y2Title)) && !series.Exists(i => i.YAxisType == AxisType.Secondary))
                    result.Add($"{name} has a secondary Y axis title ({chart.Value.y2Title}) but no serie on it: set <YAxisType>Secondary</YAxisType> on the Data element(s) of the secondary axis");
            }
            foreach (var child in view.Views) chartWiring(child, model, result);
        }

        /// <summary>
        /// Containers showing a chart or a map after a table: the chart or the map comes first, the tables after it.
        /// </summary>
        public static List<string> ViewOrder(Report report)
        {
            var result = new List<string>();
            foreach (var view in report.Views) viewOrder(view, result);
            return result;
        }

        static void viewOrder(ReportView view, List<string> result)
        {
            if (view.TemplateName == ReportViewTemplate.ContainerName)
            {
                var children = view.Views.OrderBy(i => i.SortOrder).ToList();
                var table = children.FirstOrDefault(i => i.TemplateName == ReportViewTemplate.DataTableName || i.TemplateName == ReportViewTemplate.PageTableName);
                if (table != null)
                {
                    foreach (var after in children.Skip(children.IndexOf(table) + 1).Where(i => chartEngine(i.TemplateName) != null || i.TemplateName == ReportViewTemplate.MapName))
                        result.Add($"'{after.Name}' [{after.TemplateName}] is shown below the table '{table.Name}' [{table.TemplateName}] in the Container '{view.Name}': give it the lowest <SortOrder> and renumber the tables after it");
                }
            }
            foreach (var child in view.Views) viewOrder(child, result);
        }

        /// <summary>
        /// Color mappings of an executed report (map_colors of a Map, chartjs_color_mappings, plotly_color_mappings) whose keys match none of the displayed values:
        /// every value keeps the default color, without any error.
        /// </summary>
        public static List<string> ColorMappings(Report report)
        {
            var result = new List<string>();
            foreach (var view in report.Views) colorMappings(view, null, result);
            return result;
        }

        static void colorMappings(ReportView view, ReportModel model, List<string> result)
        {
            if (view.TemplateName == ReportViewTemplate.ModelName && view.Model != null) model = view.Model;
            if (model != null && model.Pages.Count > 0)
            {
                string parameter = null, colorColumn = null;
                var keys = new List<string>();
                if (view.TemplateName == ReportViewTemplate.MapName && view.HasValue("map_colors"))
                {
                    //'value=color' entries, a 'color' entry is a palette color
                    parameter = "map_colors";
                    colorColumn = view.GetValue("map_color_column");
                    foreach (var entry in view.GetValue("map_colors").Replace("\r", "").Split(new char[] { '\n', ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var index = entry.LastIndexOf('=');
                        if (index > 0) keys.Add(entry.Substring(0, index).Trim());
                    }
                }
                else if ((view.TemplateName == ReportViewTemplate.ChartJSName && view.HasValue("chartjs_color_mappings")) || (view.TemplateName == ReportViewTemplate.ChartPlotlyName && view.HasValue("plotly_color_mappings")))
                {
                    //'label':'color' pairs of a JavaScript object
                    parameter = view.TemplateName == ReportViewTemplate.ChartJSName ? "chartjs_color_mappings" : "plotly_color_mappings";
                    keys.AddRange(Regex.Matches(view.GetValue(parameter), @"['""]([^'""]*)['""]\s*:").Select(m => m.Groups[1].Value.Trim()));
                }

                if (parameter != null && keys.Count > 0)
                {
                    //displayed values: the cells of the pages (axis labels, splitter values, color column of a map) and the names of the series
                    var values = new HashSet<string>();
                    foreach (var page in model.Pages)
                    {
                        foreach (var table in new[] { page.PageTable, page.DataTable }.Where(i => i != null))
                        {
                            //for a map, only the color column when it is found in the title row
                            int colorCol = -1;
                            if (!string.IsNullOrEmpty(colorColumn) && table == page.DataTable && table.BodyStartRow > 0)
                                for (int col = 0; col < table.ColumnCount; col++)
                                {
                                    var element = table[table.BodyStartRow - 1, col].Element;
                                    if (element != null && new[] { element.DisplayNameElTranslated, element.DisplayNameEl }.Any(n => string.Compare(n?.Trim(), colorColumn.Trim(), true) == 0)) { colorCol = col; break; }
                                }
                            for (int row = colorCol == -1 ? 0 : table.BodyStartRow; row < table.Lines.Count; row++)
                                for (int col = 0; col < table.Lines[row].Length; col++)
                                    if (colorCol == -1 || col == colorCol) values.Add((table.Lines[row][col]?.DisplayValue ?? "").Trim());
                        }
                        foreach (var serie in page.Series) values.Add((serie.SerieDisplayName ?? "").Trim());
                    }
                    if (!keys.Exists(values.Contains))
                    {
                        var sample = values.Where(i => i != "" && (string.IsNullOrEmpty(colorColumn) || i.Length < 80)).Take(6).ToList();
                        result.Add($"'{view.Name}' [{view.TemplateName}] of model '{model.Name}': no key of {parameter} ({string.Join(", ", keys.Take(6).Select(k => "'" + k + "'"))}) matches a displayed value"
                            + (sample.Count > 0 ? $" (displayed: {string.Join(", ", sample.Select(v => "'" + v + "'"))})" : ""));
                    }
                }
            }
            foreach (var child in view.Views) colorMappings(child, model, result);
        }

        /// <summary>
        /// Executes a saved report with its default criteria values (as the SealReportRunner does), then renders its views in HTML: returns the row count and a sample of each model,
        /// the errors of the execution and of the views (file and line), and optionally a picture of the result for the agent.
        /// </summary>
        public string TestReport(string fullPath, bool renderPicture)
        {
            var test = new StringBuilder();
            string htmlPath = null;
            try
            {
                var testReport = Report.LoadFromFile(fullPath, Repository);
                if (!string.IsNullOrEmpty(testReport.LoadErrors))
                {
                    test.Append($"TEST FAILED: the report does not load: {testReport.LoadErrors}");
                    return test.ToString();
                }

                testReport.SkipExternalViewer = true;
                testReport.SecurityContext = SecurityContext;
                testReport.ExecutionContext = ReportExecutionContext.TaskScheduler;
                testReport.CurrentViewGUID = testReport.ViewGUID;
                var notDisplayed = testReport.Models.Where(m => m.Elements.Count > 0 && !testReport.ExecutionModels.Contains(m)).Select(m => m.Name).ToList();
                var emptyCriteria = testReport.ExecutionModels.SelectMany(m => m.Restrictions.Concat(m.AggregateRestrictions))
                    .Where(r => r.Prompt != PromptType.None && !r.HasValue).Select(r => r.DisplayNameEl).Distinct().ToList();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var execution = new ReportExecution() { Report = testReport };
                execution.Execute();
                var timedOut = false;
                while (testReport.Status != ReportStatus.Executed && !testReport.HasErrors && !testReport.Cancel)
                {
                    if (_tool?.CurrentToolCall?.CancelOperation?.Cancel == true) { testReport.Cancel = true; break; }
                    if (watch.Elapsed.TotalSeconds > TestTimeoutSeconds) { testReport.Cancel = true; timedOut = true; break; }
                    Thread.Sleep(200);
                }

                if (timedOut)
                    test.Append($"TEST WARNING: the execution was still running after {TestTimeoutSeconds} s and was cancelled: with its default criteria values the report is too broad (or too slow). Set default values that restrict the result, then save it again.");
                else if (testReport.HasErrors)
                    test.Append($"TEST FAILED: the report does not execute: {testReport.ExecutionErrors}\r\nThe file is saved but broken: fix it and save it again. Never present this report as working.");
                else if (!testReport.Cancel)
                {
                    test.Append($"Test execution with the default criteria values ({watch.Elapsed.TotalSeconds:0.0} s):");
                    var criteria = CriteriaApplied(testReport);
                    if (criteria.Count > 0) test.Append("\r\nCriteria applied (check that each value is the one asked, e.g. the name of an identifier): " + string.Join("; ", criteria));
                    var noRow = false;
                    foreach (var m in testReport.ExecutionModels)
                    {
                        var rows = m.ResultTable == null ? 0 : m.ResultTable.Rows.Count;
                        test.Append($"\r\n- model '{m.Name}': {rows} row(s)");
                        //Limit reached: the agent offers to remove it (a map, a chart or a total on detail rows is otherwise wrong), never removes it alone
                        if (m.MaxNumberOfRecords > 0 && rows >= m.MaxNumberOfRecords) test.Append($" (the limit of {m.MaxNumberOfRecords} records is reached: the real result is larger; tell the user and offer to show all the rows, with no_record_limit once he agrees, or a filter or a grouping for a very large result)");
                        if (rows == 0) noRow = true;
                        else
                        {
                            //Sample only: drop the truncation note, which would invite to add restrictions
                            var sample = System.Text.Json.Nodes.JsonNode.Parse(m.GetResultTableTranslatedJson(3).Item1);
                            if (sample is System.Text.Json.Nodes.JsonObject sampleObj) { sampleObj.Remove("note"); sampleObj.Remove("row_count"); sampleObj.Remove("rows_shown"); }
                            test.Append(", first rows: " + sample?.ToJsonString());
                        }
                    }
                    if (noRow)
                        test.Append("\r\nTEST WARNING: no row with the default criteria values. Check the filter values (spelling, case, enumerated ids) with database_get_sample_values or database_execute_query; if no row is really the expected answer, tell the user.");
                    foreach (var empty in EmptyColumns(testReport)) test.Append("\r\nTEST WARNING: " + empty);
                    var executionWarnings = (testReport.ExecutionMessages ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Contains("Warning", StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
                    if (executionWarnings.Count > 0) test.Append("\r\nTEST WARNING: " + string.Join(" ", executionWarnings));

                    //--- Rendering of the views (as the SealReportRunner): a view template or a view parameter in error fails here, with its file and line
                    htmlPath = FileHelper.GetUniqueFileName(Path.Combine(testReport.GenerationFolder, "ai_test.html"), "", true);
                    try
                    {
                        execution.GenerateHTMLResult(false, htmlPath);
                    }
                    catch (Exception ex)
                    {
                        testReport.ExecutionErrors += ex.Message;
                    }
                    if (testReport.HasErrors)
                    {
                        test.Append($"\r\nVIEW RENDER FAILED: the views do not render: {testReport.ExecutionErrors.Trim()}\r\nThe file is saved but broken: fix the view (template, parameters, structure) and save it again. Never present this report as working.");
                    }
                    else
                    {
                        test.Append($"\r\nViews rendered without error ({new FileInfo(htmlPath).Length / 1024} KB of HTML):");
                        if (testReport.ExecutionView != null) viewTree(test, testReport.ExecutionView, 0);
                        if (renderPicture) test.Append("\r\n" + takePicture(htmlPath));
                        var colors = ColorMappings(testReport);
                        if (colors.Count > 0)
                            test.Append($"\r\nTEST WARNING: color mapping(s) without effect, every value keeps the default color: {string.Join("; ", colors)}. Use the labels exactly as displayed (case, accents, spaces) and save it again; never describe these colors as applied.");
                    }
                }
                if (notDisplayed.Count > 0)
                    test.Append($"\r\nTEST WARNING: model(s) {string.Join(", ", notDisplayed.Select(n => "'" + n + "'"))} are displayed by no view, so they are never executed.");
                var charts = EmptyCharts(testReport);
                if (charts.Count > 0)
                    test.Append($"\r\nTEST WARNING: empty chart(s), each chart view reads the serie of its own engine: {string.Join("; ", charts)}. Set the serie on the Data element(s) of the model, or remove the chart view.");
                var wiring = ChartWiring(testReport);
                if (wiring.Count > 0)
                    test.Append($"\r\nTEST WARNING: chart(s) wrongly built, rendered without error but not as described: {string.Join("; ", wiring)}. Fix the model and save it again; never describe these charts as working.");
                var order = ViewOrder(testReport);
                if (order.Count > 0)
                    test.Append($"\r\nTEST WARNING: chart or map below a table: {string.Join("; ", order)}.");
                if (emptyCriteria.Count > 0)
                    test.Append($"\r\nNote: prompted criteria without default value (not applied until the user fills them): {string.Join(", ", emptyCriteria)}.");
            }
            catch (Exception ex) { test.Append($"TEST FAILED: {ex.Message}"); }
            finally
            {
                try { if (htmlPath != null && File.Exists(htmlPath)) File.Delete(htmlPath); } catch { }
            }
            return test.ToString();
        }

        /// <summary>
        /// Columns of an executed report having no value on any row: a join finding no match gives such columns without any error.
        /// </summary>
        public static List<string> EmptyColumns(Report report)
        {
            var result = new List<string>();
            foreach (var model in report.ExecutionModels)
            {
                var table = model.ResultTableTranslated;
                if (table == null || table.Rows.Count == 0) continue;
                var empty = table.Columns.Cast<DataColumn>().Where(c => table.AsEnumerable().All(r => string.IsNullOrWhiteSpace(Convert.ToString(r[c])))).Select(c => "'" + c.ColumnName + "'").ToList();
                if (empty.Count > 0)
                    result.Add($"model '{model.Name}': no value on any of the {table.Rows.Count} row(s) for {string.Join(", ", empty)}. A column of a joined table empty on every row means that the join finds no match (compare the key values on both sides with database_get_sample_values), and a map without coordinates shows no point. Fix it, or tell the user; never present these columns or this map as working.");
            }
            return result;
        }

        /// <summary>
        /// Texts of the restrictions having a value in the execution (label, operator and values, with the display values of the enumerated lists)
        /// </summary>
        public static List<string> CriteriaApplied(Report report)
        {
            try
            {
                return report.AllExecutionRestrictions.Where(i => i.HasValue).Select(i => i.DisplayText).Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        /// <summary>
        /// Takes a picture of the HTML result with the headless browser and adds it to the result of the tool call when the provider of the agent accepts images.
        /// </summary>
        string takePicture(string htmlPath)
        {
            var toolCall = _tool?.CurrentToolCall;
            if (toolCall == null || !toolCall.AcceptsImages) return "Picture not taken: the AI provider of this agent does not accept images in a tool result, rely on the text result.";
            try
            {
                var picture = Task.Run(async () =>
                {
                    await using (var browser = await HeadlessBrowser.Open(Repository, htmlPath))
                    {
                        //Charts are animated
                        await Task.Delay(1000);
                        var width = await browser.Page.EvaluateExpressionAsync<int>("document.documentElement.scrollWidth");
                        var height = await browser.Page.EvaluateExpressionAsync<int>("document.documentElement.scrollHeight");
                        return await browser.Page.ScreenshotDataAsync(new ScreenshotOptions()
                        {
                            Type = ScreenshotType.Jpeg,
                            Quality = 75,
                            CaptureBeyondViewport = true,
                            Clip = new PuppeteerSharp.Media.Clip() { X = 0, Y = 0, Width = Math.Max(1, Math.Min(width, HeadlessBrowser.ViewportWidth)), Height = Math.Max(1, Math.Min(height, MaxPictureHeight)) }
                        });
                    }
                }).Result;
                toolCall.ResultImages.Add(new AIToolResultImage() { Data = picture, MediaType = "image/jpeg" });
                return $"A picture of the rendered report is attached ({picture.Length / 1024} KB, top {MaxPictureHeight} pixels at most).";
            }
            catch (Exception ex)
            {
                return $"Picture not taken: {(ex.InnerException ?? ex).Message}";
            }
        }

        #endregion

        #region Execution for the agent

        /// <summary>
        /// Maximum duration of an execution for the agent (tools report_execute_get_data and report_execute_from_xml)
        /// </summary>
        public const int ExecutionTimeoutSeconds = 120;

        /// <summary>
        /// Maximum number of rows of a model returned to the agent
        /// </summary>
        public const int MaxRowsForAgent = 100;

        /// <summary>
        /// Executes a saved report and returns its result for the agent (tool report_execute_get_data). The values of its prompted criteria can be set by a JSON array
        /// of {name, operator, values}: the criteria not prompted stay as defined in the report.
        /// </summary>
        public string ExecuteSaved(string path, string modelName, string criteriaJson)
        {
            if (SecurityContext == null) return "Error: no security context available.";
            var error = ResolveExistingReportPath(path, out string fullPath);
            if (error != null) return error;
            if (!SecurityContext.HasFolderRight(Path.GetDirectoryName(fullPath), (int)FolderRight.Execute)) return $"Error: access denied to '{path}'.";

            Report report;
            try { report = Report.LoadFromFile(fullPath, Repository); }
            catch (Exception ex) { return $"Error loading report: {ex.Message}"; }
            if (!string.IsNullOrEmpty(report.LoadErrors)) return $"Error loading report '{path}': {report.LoadErrors}";

            if (!string.IsNullOrWhiteSpace(criteriaJson))
            {
                error = ApplyCriteria(report, criteriaJson);
                if (error != null) return error;
            }
            return ExecuteForAgent(report, $"'{path}'", modelName);
        }

        /// <summary>
        /// Validates and executes a report XML without saving it (tool report_execute_from_xml): same checks as report_create_from_xml (code level, references to the data sources),
        /// all the models having elements are executed, and the result is returned for the agent. The same XML can then be saved with report_create_from_xml.
        /// </summary>
        public string ExecuteFromXml(string xml, string modelName)
        {
            if (SecurityContext == null) return "Error: no security context available.";
            XDocument doc;
            try { doc = XDocument.Parse(xml); }
            catch (Exception ex) { return $"Error: {ex.Message}"; }
            if (doc.Root == null || doc.Root.Name.LocalName != "Report") return "Error: the root element must be <Report>.";

            string tempPath = null;
            try
            {
                var generatedSql = new List<string>();
                var error = ResolveEnumsFromColumns(doc, generatedSql);
                if (error != null) return error;

                if (_tool != null)
                {
                    error = _tool.CheckReportCode(ToXmlText(doc), null, "(report executed without save)", generatedSql);
                    if (error != null) return error;
                }

                //No view is needed: a root view is added if missing, and every model having elements is executed
                var views = doc.Root.Element("Views");
                if (views == null) { views = new XElement("Views"); doc.Root.Add(views); }
                var rootView = views.Elements("ReportView").FirstOrDefault(i => (string)i.Element("GUID") == (string)doc.Root.Element("ViewGUID")) ?? views.Elements("ReportView").FirstOrDefault();
                if (rootView == null)
                {
                    rootView = new XElement("ReportView", new XElement("GUID", Guid.NewGuid().ToString()), new XElement("Name", "View"), new XElement("TemplateName", ReportViewTemplate.ReportName));
                    views.Add(rootView);
                }
                doc.Root.Element("ViewGUID")?.Remove();
                doc.Root.Add(new XElement("ViewGUID", (string)rootView.Element("GUID")));

                var warnings = new List<string>();
                error = Validate(doc, null, true, null, false, warnings, out int limitedModels);
                if (error != null) return error;

                var parameters = rootView.Element("Parameters");
                if (parameters == null) { parameters = new XElement("Parameters"); rootView.Add(parameters); }
                parameters.Elements("Parameter").Where(i => (string)i.Element("Name") == Parameter.ForceModelsLoad).Remove();
                parameters.Add(new XElement("Parameter", new XElement("Name", Parameter.ForceModelsLoad), new XElement("Value", "True")));

                var text = ToXmlText(doc);
                error = CheckDeserialization(text);
                if (error != null) return error;
                error = CheckUnknownElements(text, null);
                if (error != null) return error;

                tempPath = FileHelper.GetUniqueFileName(FileHelper.TempApplicationDirectory, "ai_query." + Repository.SealReportFileExtension, "", true);
                File.WriteAllText(tempPath, text, Encoding.UTF8);
                var report = Report.LoadFromFile(tempPath, Repository);
                if (!string.IsNullOrEmpty(report.LoadErrors)) return $"Error: the report does not load: {report.LoadErrors}";

                var result = new StringBuilder("Executed without saving (nothing written in the repository).");
                if (limitedModels > 0) result.Append($"\r\nNote: the result is limited to {DefaultMaxNumberOfRecords} records (<MaxNumberOfRecords>).");
                if (warnings.Count > 0) result.Append("\r\nWarning: " + string.Join("; ", warnings) + ".");
                result.Append("\r\n" + ExecuteForAgent(report, "the report", modelName));
                if (!report.HasErrors)
                {
                    if (report.ExecutionModels.Any(m => m.ResultTable != null && m.ResultTable.Rows.Count == 0))
                        result.Append("\r\nWARNING: no row. Do not conclude that the data does not exist: read the real values of the filtered columns with database_get_sample_values (a code can be written differently in the data, e.g. '1' for '01') or run again without the filter, then fix the filter or tell the user what was checked.");
                    foreach (var empty in EmptyColumns(report)) result.Append("\r\nWARNING: " + empty);
                }
                return result.ToString();
            }
            catch (Exception ex) { return $"Error: {ex.Message}"; }
            finally
            {
                try { if (tempPath != null && File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
        }

        /// <summary>
        /// Executes a loaded report and returns for the agent the criteria applied, then for each model its row count, aggregated metrics and first rows.
        /// </summary>
        string ExecuteForAgent(Report report, string label, string modelName)
        {
            //Model name: exact match, else case-insensitive (e.g. 'Chiffres clés Finances' for 'Chiffres clés finances')
            modelName = modelName?.Trim();
            var models = report.Models.Where(m => string.IsNullOrEmpty(modelName) || m.Name == modelName).ToList();
            if (models.Count == 0 && !string.IsNullOrEmpty(modelName)) models = report.Models.Where(m => string.Equals(m.Name?.Trim(), modelName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (models.Count == 0)
            {
                return string.IsNullOrEmpty(modelName) ? "No models found in report." : $"No model named '{modelName}' found. Available: {string.Join(", ", report.Models.Select(m => m.Name))}.";
            }

            //Required criteria: refused without value, as the Web Report Server does (the result would cover the whole data, e.g. every commune of France)
            //All the models: a Fiche puts its required criterion on a reference model without element ('_Reference'), the other models use it
            var missing = report.Models.SelectMany(m => m.Restrictions.Concat(m.AggregateRestrictions)).Concat(report.InputValues)
                .Where(r => r.Prompt != PromptType.None && r.Required && !r.HasValue)
                .Select(r => r.DisplayNameEl).Distinct().ToList();
            if (missing.Count > 0)
            {
                return $"Error: {label} requires a value for the criteria {string.Join(", ", missing.Select(i => $"'{i}'"))}. Execute it again with these criteria " +
                    $"(e.g. criteria [{{\"name\":\"{missing[0]}\",\"values\":[\"...\"]}}]); report_get_detail lists the criteria and their values.";
            }

            try
            {
                //Data-fetch only: never launch the OS external result viewer (PDF, Excel, ...).
                report.SkipExternalViewer = true;
                //The agent reads the result tables only: no view is rendered, and only the model asked is executed (a Fiche may have dozens of models)
                report.DataOnly = true;
                if (!string.IsNullOrEmpty(modelName)) report.ExecutionModelsFilter = models;
                //The user of the tool call: Pre SQL and scripts of the sources depend on it
                report.SecurityContext = SecurityContext;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var execution = new ReportExecution() { Report = report };
                execution.Execute();
                while (report.Status != ReportStatus.Executed && !report.HasErrors && !report.Cancel)
                {
                    if (_tool?.CurrentToolCall?.CancelOperation?.Cancel == true) { report.Cancel = true; break; }
                    if (watch.Elapsed.TotalSeconds > ExecutionTimeoutSeconds)
                    {
                        report.Cancel = true;
                        return $"Error: the execution of {label} was still running after {ExecutionTimeoutSeconds} s and was cancelled: restrict the criteria.";
                    }
                    Thread.Sleep(200);
                }
            }
            catch (Exception ex) { return $"Error executing {label}: {ex.Message}"; }

            if (report.HasErrors) return $"Error executing {label}:\r\n{report.ExecutionErrors}";

            var sb = new StringBuilder();
            var criteria = CriteriaApplied(report);
            sb.AppendLine("=== CRITERIA APPLIED ===");
            sb.AppendLine(criteria.Count == 0 ? "(none)" : string.Join("\r\n", criteria.Select(i => "- " + i)));
            sb.AppendLine("Check that each value is the one asked (e.g. the name shown for an identifier) before giving the figures.");
            sb.AppendLine();
            foreach (var model in models)
            {
                sb.AppendLine($"=== Model: {model.Name} ===");
                if (model.ResultTable == null)
                {
                    sb.AppendLine(model.Elements.Count == 0 ? "Not executed: the model has no element." : "Not executed: the model is displayed by no view (pass its name in model_name to execute it).");
                    sb.AppendLine();
                    continue;
                }
                //Cap the rows sent to the AI: a full result table can exceed the model's context window.
                var (tableJson, aggJson) = model.GetResultTableTranslatedJson(MaxRowsForAgent);
                if (model.MaxRowsReached)
                {
                    var limit = model.MaxRowsOfModel ? "maximum number of records of the report" : "maximum rows of the user's access";
                    var order = model.MaxRowsOrderBy;
                    sb.AppendLine(order != null
                        ? $"WARNING: only the first {model.MaxRowsLimit} rows in the order {(order == "" ? "of the report" : order)} were loaded ({limit}): the metrics, totals and rows below cover these rows only, not the complete result. " +
                            "Say it to the user (e.g. the most recent rows only), or execute again with criteria (e.g. a territory or a year) before giving totals."
                        : $"WARNING: only {model.MaxRowsLimit} rows were loaded ({limit}): the metrics, totals and rows below cover these rows only, " +
                            "which are an arbitrary part of the data (sorted after reading: the first rows are not the first ones of the complete result). Execute again with criteria (e.g. a territory or a year) before giving figures, or tell the user the result is partial.");
                }
                if (model.ResultTable.Rows.Count == 0)
                {
                    //A value typed in a free text criterion may match nothing (spelling, abbreviation, code instead of a name)
                    var typed = model.ExecutionRestrictions.Union(model.ExecutionAggregateRestrictions)
                        .Where(i => !i.IsEnum && i.IsText && i.HasValue1 && (i.Prompt != PromptType.None || i.AllowAPI))
                        .Select(i => $"'{i.DisplayNameEl}' = '{i.Value1}'").Distinct().ToList();
                    if (typed.Count > 0) sb.AppendLine($"NOTE: no row. Check the text typed in {string.Join(", ", typed)} (spelling, abbreviation, a code instead of a name) with database_get_sample_values or a report listing the values, before telling the user there is no data.");
                }
                sb.AppendLine("PRE-AGGREGATED METRICS:");
                sb.AppendLine(aggJson);
                sb.AppendLine("DATA:");
                sb.AppendLine(tableJson);
                sb.AppendLine();
            }
            if (!string.IsNullOrWhiteSpace(report.ExecutionMessages))
            {
                sb.AppendLine("=== EXECUTION MESSAGES ===");
                sb.AppendLine(report.ExecutionMessages);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Sets the values of the prompted criteria of a report from a JSON array of {name, operator, values} (or value). The name is the label of the criterion
        /// (or its column name, or a part of the label designating one criterion only). For an enumerated list, a value is an identifier, a display value, the label of one value only (e.g. 'Name' for 'Name (code)') or 'label (code)' whose code identifies one value; a part of a label is refused with the close values. A criterion prompted for one value accepts one value only.
        /// Returns an error or null.
        /// </summary>
        public static string ApplyCriteria(Report report, string criteriaJson)
        {
            var prompted = report.AllRestrictions.Where(i => i.Prompt != PromptType.None || i.AllowAPI).Distinct().ToList();
            string available() => prompted.Count == 0 ? "the report has no prompted criterion" : "prompted criteria: " + string.Join(", ", prompted.Select(i => $"'{i.DisplayNameEl}'").Distinct());

            JsonElement root;
            try
            {
                using var document = JsonDocument.Parse(criteriaJson);
                root = document.RootElement.Clone();
            }
            catch (Exception ex) { return $"Error: invalid 'criteria': {ex.Message}"; }
            if (root.ValueKind == JsonValueKind.Object) root = root.TryGetProperty("criteria", out var c) ? c : root;
            if (root.ValueKind != JsonValueKind.Array) return "Error: 'criteria' must be an array of {name, operator, values}.";

            foreach (var item in root.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) return "Error: each criterion must be an object {name, operator, values}.";
                var name = item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString().Trim() : null;
                if (string.IsNullOrEmpty(name)) return $"Error: a criterion has no 'name' ({available()}).";

                var values = new List<string>();
                void addValue(JsonElement v)
                {
                    if (v.ValueKind == JsonValueKind.Array) { foreach (var i in v.EnumerateArray()) addValue(i); }
                    else if (v.ValueKind == JsonValueKind.String) values.Add(v.GetString());
                    else if (v.ValueKind != JsonValueKind.Null) values.Add(v.GetRawText());
                }
                if (item.TryGetProperty("values", out var vs)) addValue(vs);
                if (item.TryGetProperty("value", out var vv)) addValue(vv);

                bool matches(ReportRestriction r) => string.Equals(r.DisplayNameEl, name, StringComparison.OrdinalIgnoreCase) || string.Equals(r.DisplayNameElTranslated, name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(r.MetaColumn?.DisplayName, name, StringComparison.OrdinalIgnoreCase);
                var restrictions = prompted.Where(matches).ToList();
                if (restrictions.Count == 0)
                {
                    //Partial label designating one criterion only, e.g. 'Département' for 'Département de la mutation'
                    var partial = prompted.Where(i => (i.DisplayNameEl ?? "").Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (partial.Select(i => i.DisplayNameEl).Distinct().Count() == 1) restrictions = partial;
                }
                if (restrictions.Count == 0) return $"Error: unknown criterion '{name}' ({available()}). Only the prompted criteria can be set.";

                Operator? newOperator = null;
                var operatorName = item.TryGetProperty("operator", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString().Trim() : null;
                if (!string.IsNullOrEmpty(operatorName))
                {
                    if (!Enum.TryParse(operatorName, true, out Operator op) || op == Operator.ValueOnly) return $"Error: invalid operator '{operatorName}' for '{name}' (e.g. Equal, NotEqual, Contains, StartsWith, Between, Greater, SmallerEqual, IsNull, IsNotEmpty).";
                    newOperator = op;
                }

                //Criterion prompted for one value (or two): more values were silently cut by a model and kept by another
                var maxValues = restrictions.Any(i => i.Prompt == PromptType.PromptOneValue) ? 1 : restrictions.Any(i => i.Prompt == PromptType.PromptTwoValues) ? 2 : 0;
                if (maxValues > 0 && values.Distinct().Count() > maxValues)
                    return $"Error: the criterion '{name}' accepts only {(maxValues == 1 ? "one value" : "two values")} ({values.Distinct().Count()} given): execute the report once per value.";

                foreach (var restriction in restrictions)
                {
                    if (newOperator != null && newOperator != restriction.Operator)
                    {
                        if (restriction.OperatorStyle != RestrictionOperatorStyle.Visible && restriction.OperatorStyle != RestrictionOperatorStyle.VisibleWithNulls)
                            return $"Error: the operator of '{name}' cannot be changed (it is fixed to '{restriction.Operator}' in the report): set only its values.";
                        //The values of an enumerated list are compared as a whole: another operator would give an empty SQL restriction
                        var allowedOperators = restriction.IsEnumRE ? new List<Operator> { Operator.Equal, Operator.NotEqual, Operator.IsNull, Operator.IsNotNull } : restriction.AllowedOperators.Where(i => i != Operator.ValueOnly).ToList();
                        if (!allowedOperators.Contains(newOperator.Value))
                            return $"Error: the operator '{newOperator}' is not allowed for '{name}' (allowed: {string.Join(", ", allowedOperators)}).{(restriction.IsEnumRE ? " It has an enumerated list: pass one or several values of the list with Equal." : "")}";
                        restriction.Operator = newOperator.Value;
                    }

                    if (restriction.IsEnumRE && restriction.EnumRE != null)
                    {
                        var ids = new List<string>();
                        foreach (var value in values)
                        {
                            var error = resolveEnumValue(restriction, name, value, out string id);
                            if (error != null) return error;
                            if (!ids.Contains(id)) ids.Add(id);
                        }
                        //A list per restriction: several restrictions of the same name (one per model) must not share the same list
                        restriction.EnumValues = ids.ToList();
                    }
                    else
                    {
                        if (values.Count > 4) return $"Error: too many values for '{name}' (4 at most).";
                        ReportExecution.SetRestrictions(report, restriction, values.ElementAtOrDefault(0), values.ElementAtOrDefault(1), values.ElementAtOrDefault(2), values.ElementAtOrDefault(3), false);
                        if (!string.IsNullOrEmpty(restriction.ValidationErrors)) return $"Error: invalid value for '{name}': {restriction.ValidationErrors.Trim()}";
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// Keeps the labels having the value as a whole word when there are some, e.g. 'Ain' for '01 - Ain' and not for 'Ille-et-Vilaine'
        /// </summary>
        public static List<MetaEV> PreferWholeWord(List<MetaEV> values, Func<MetaEV, string> label, string value)
        {
            var regex = new Regex($@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(value)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase);
            var wholeWords = values.Where(i => regex.IsMatch(label(i) ?? "")).ToList();
            return wholeWords.Count > 0 ? wholeWords : values;
        }

        /// <summary>
        /// Orders the values by closeness to a text, the labels and the text being compared without their code (see LabelWithoutCode),
        /// ignoring the case, the accents and the punctuation (see CloseTier and CloseRank); within a group, by edit distance, then the labels
        /// having the text with letters missing (see MissingLettersRank), then in the order of the values
        /// </summary>
        public static List<MetaEV> OrderByCloseness(List<MetaEV> values, Func<MetaEV, string> label, string text)
        {
            return rankByCloseness(values, label, text).Select(i => i.Value).ToList();
        }

        /// <summary>
        /// Values close to a text (CloseTier below NotClose), the closest first (see OrderByCloseness)
        /// </summary>
        public static List<MetaEV> CloseValues(List<MetaEV> values, Func<MetaEV, string> label, string text)
        {
            return rankByCloseness(values, label, text).Where(i => i.Tier < NotClose).Select(i => i.Value).ToList();
        }

        static List<(MetaEV Value, int Tier)> rankByCloseness(List<MetaEV> values, Func<MetaEV, string> label, string text)
        {
            var normalizedText = NormalizeLabel(LabelWithoutCode(text));
            return values.Select((value, index) =>
            {
                var normalizedLabel = NormalizeLabel(LabelWithoutCode(label(value)));
                var tier = CloseTier(normalizedLabel, normalizedText, out int distance);
                return new { value, index, tier, distance, rank = CloseRank(tier, distance), missing = MissingLettersRank(normalizedLabel, normalizedText) };
            }).OrderBy(i => i.rank).ThenBy(i => i.distance).ThenBy(i => i.missing).ThenBy(i => i.index).Select(i => (i.value, i.tier)).ToList();
        }

        /// <summary>
        /// Rank of a label to display the close values (see CloseTier), the lowest first: the tier, except an almost equal label with two edits
        /// ranked after the labels starting with the text or having it as a whole word (e.g. 'La Rochelle' before 'Rodelle' for 'Rochelle').
        /// The tier itself is unchanged: it decides when a search stops
        /// </summary>
        public static int CloseRank(int tier, int distance)
        {
            return tier == 1 && distance > 1 ? 9 : tier * 2;
        }

        /// <summary>
        /// Rank of a normalized label for a text typed with letters missing, the most frequent spelling mistake: 0 text being the label
        /// without one of its doubled letters (e.g. 'renes' for 'rennes'), 1 text being a subsequence of the label (e.g. 'renes' for 'reynes'), 2 otherwise
        /// </summary>
        public static int MissingLettersRank(string label, string text)
        {
            label ??= ""; text ??= "";
            if (label.Length == text.Length + 1)
            {
                for (int i = 0; i < label.Length - 1; i++)
                {
                    if (label[i] == label[i + 1] && label.Remove(i, 1) == text) return 0;
                }
            }
            int j = 0;
            foreach (var c in label)
            {
                if (j < text.Length && c == text[j]) j++;
            }
            return j == text.Length ? 1 : 2;
        }

        /// <summary>
        /// Tier of a label not close to the text (see CloseTier)
        /// </summary>
        public const int NotClose = 8;

        /// <summary>
        /// Closeness of a normalized label to a normalized text (see NormalizeLabel), the lowest the closest: 0 equal, 1 almost equal (a spelling mistake),
        /// 2 label starting with the text as a whole word, 3 label starting with the text, 4 text as a whole word of the label, 5 label containing the text,
        /// 6 label containing a word of the text, 7 small edit distance, NotClose otherwise
        /// </summary>
        public static int CloseTier(string label, string text, out int distance)
        {
            label ??= ""; text ??= "";
            distance = DamerauLevenshteinDistance(label, text);
            if (label == text) return 0;
            if (text.Length == 0) return NotClose;
            if (text.Length >= 4 && distance <= (text.Length >= 8 ? 2 : 1)) return 1;
            if (label.StartsWith(text + " ", StringComparison.Ordinal)) return 2;
            if (label.StartsWith(text, StringComparison.Ordinal)) return 3;
            if ((" " + label + " ").Contains(" " + text + " ", StringComparison.Ordinal)) return 4;
            if (label.Contains(text, StringComparison.Ordinal)) return 5;
            if (text.Split(' ').Any(w => w.Length >= 4 && label.Contains(w, StringComparison.Ordinal))) return 6;
            if (text.Length >= 4 && distance <= Math.Max(2, text.Length / 4)) return 7;
            return NotClose;
        }

        /// <summary>
        /// Label of a display value without its code: without a code in parentheses at the end ('Name (code)') or a code followed by a dash at the start ('01 - Name')
        /// </summary>
        public static string LabelWithoutCode(string display)
        {
            var result = (display ?? "").Trim();
            var withoutEnd = Regex.Replace(result, @"\s*\([^()]*\)$", "").Trim();
            if (withoutEnd.Length > 0) result = withoutEnd;
            var match = Regex.Match(result, @"^(\S{1,12})\s+-\s+(.+)$");
            if (match.Success && match.Groups[1].Value.Any(char.IsDigit)) result = match.Groups[2].Value.Trim();
            return result;
        }

        /// <summary>
        /// Values whose display value (or identifier) ends with the code given in parentheses, e.g. 'Name (59)' for '59'
        /// </summary>
        public static List<MetaEV> FindByCodeInParentheses(List<MetaEV> values, string code)
        {
            code = (code ?? "").Trim();
            if (code.Length == 0 || code.Contains('(') || code.Contains(')')) return new List<MetaEV>();
            bool hasCode(string display) => string.Equals(GetCodeInParentheses(display, out _), code, StringComparison.OrdinalIgnoreCase);
            return values.Where(i => hasCode(i.DisplayRestriction) || hasCode(i.DisplayValue) || hasCode(i.Id)).GroupBy(i => i.Id).Select(i => i.First()).ToList();
        }

        /// <summary>
        /// Splits a value 'label (code)': returns the code in parentheses at the end (null if none) and the label before it
        /// </summary>
        public static string GetCodeInParentheses(string value, out string label)
        {
            label = value;
            var match = Regex.Match(value ?? "", @"^(.*\S)\s*\(([^()]+)\)\s*$");
            if (!match.Success || string.IsNullOrWhiteSpace(match.Groups[2].Value)) return null;
            label = match.Groups[1].Value.Trim();
            return match.Groups[2].Value.Trim();
        }

        /// <summary>
        /// Label to compare: lower case, without accents, the ligatures written with two letters ('œ' as 'oe', 'æ' as 'ae', 'ß' as 'ss'),
        /// the characters other than letters and digits replaced by a space
        /// </summary>
        public static string NormalizeLabel(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder();
            foreach (var c in text.Normalize(NormalizationForm.FormD))
            {
                var category = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                var lower = char.ToLowerInvariant(c);
                if (lower == 'œ') sb.Append("oe");
                else if (lower == 'æ') sb.Append("ae");
                else if (lower == 'ß') sb.Append("ss");
                else sb.Append(char.IsLetterOrDigit(c) ? lower : ' ');
            }
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        /// <summary>
        /// Number of single-character edits (insertion, deletion, substitution, transposition of two adjacent characters) between two texts
        /// </summary>
        public static int DamerauLevenshteinDistance(string a, string b)
        {
            a ??= ""; b ??= "";
            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
            return d[a.Length, b.Length];
        }

        /// <summary>
        /// True if the values are empty or have the value as a whole word (see PreferWholeWord)
        /// </summary>
        public static bool IsWholeWord(List<MetaEV> values, Func<MetaEV, string> label, string value)
        {
            if (values.Count == 0) return true;
            var regex = new Regex($@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(value)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase);
            return values.Any(i => regex.IsMatch(label(i) ?? ""));
        }

        /// <summary>
        /// Number of single-character edits (insertion, deletion, substitution) between two texts
        /// </summary>
        public static int LevenshteinDistance(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b?.Length ?? 0;
            if (string.IsNullOrEmpty(b)) return a.Length;
            var previous = new int[b.Length + 1];
            var current = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) previous[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                }
                (previous, current) = (current, previous);
            }
            return previous[b.Length];
        }

        /// <summary>
        /// Identifier of a value of the enumerated list of a criterion: identifier, display value, label of one value only (ignoring the case, the accents and
        /// the code of the display value, e.g. 'Name' for 'Name (code)'), or value 'label (code)' whose code identifies one value.
        /// A part of a label only (e.g. 'Name' for 'Other-Name (code)') is refused with the close values.
        /// </summary>
        static string resolveEnumValue(ReportRestriction restriction, string name, string value, out string id)
        {
            id = null;
            //A value typed with decomposed accents ('e' + combining circumflex) differs from the composed value of the list, while it is displayed the same
            if (!string.IsNullOrEmpty(value) && !value.IsNormalized(NormalizationForm.FormC)) value = value.Normalize(NormalizationForm.FormC);
            var enumRE = restriction.EnumRE;
            var candidates = new List<MetaEV>(restriction.MetaEnumValuesRE ?? new List<MetaEV>());
            void addCandidates(IEnumerable<MetaEV> values) { foreach (var v in values) if (!candidates.Exists(j => j.Id == v.Id)) candidates.Add(v); }
            string accept(MetaEV ev, out string resultId)
            {
                //List loaded on demand: the value is added to the list, so its display value is known
                if (enumRE.IsLoadOnDemand) enumRE.AddValues(new List<MetaEV> { ev });
                resultId = ev.Id;
                return null;
            }
            List<MetaEV> distinct(IEnumerable<MetaEV> values) => values.GroupBy(i => i.Id).Select(i => i.First()).ToList();
            bool isDisplay(MetaEV ev) => string.Equals(ev.DisplayRestriction, value, StringComparison.OrdinalIgnoreCase) || string.Equals(ev.DisplayValue, value, StringComparison.OrdinalIgnoreCase);
            string ambiguous(List<MetaEV> values, string hint) => $"Error: the value '{value}' of '{name}' is ambiguous, it matches: {string.Join(", ", values.Take(20).Select(i => $"'{i.DisplayRestriction}' (id {i.Id})"))}{(values.Count > 20 ? ", ..." : "")}. Choose the one asked{hint} and pass its id.";
            //Texts searched in the database, and the first search that failed (e.g. a timeout): it is logged and told, the value is then not known to be absent
            var searched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Exception searchException = null;
            List<MetaEV> search(string text)
            {
                searched.Add(text);
                try { return enumRE.GetSubSetValues(text, null); }
                catch (Exception ex)
                {
                    if (searchException == null) Helper.WriteLogException($"resolveEnumValue '{name}' '{value}'", ex);
                    searchException ??= ex;
                    return null;
                }
            }

            //List filtered by the database: search the value typed
            if (enumRE.HasDynamicDisplay)
            {
                var results = search(value);
                if (results == null) return $"Error: the values of '{name}' cannot be searched: {searchException.Message}";
                addCandidates(results);
            }

            var found = candidates.FirstOrDefault(i => i.Id == value) ?? candidates.FirstOrDefault(isDisplay);
            if (found != null) return accept(found, out id);

            //Value 'label (code)' not found as a whole: the code identifies the value (identifier, or '(code)' in its display value),
            //e.g. 'Name (code)' with a misspelled name or a display value whose name differs
            var code = GetCodeInParentheses(value, out string label);
            if (code != null)
            {
                if (enumRE.IsLoadOnDemand)
                {
                    enumRE.EnsureValues(new List<string>() { code });
                    addCandidates(enumRE.Values.Where(i => i.Id == code));
                }
                if (enumRE.HasDynamicDisplay) addCandidates(search(code) ?? new List<MetaEV>());
                var byCode = distinct(candidates.Where(i => i.Id == code || (i.DisplayRestriction ?? "").Contains($"({code})", StringComparison.OrdinalIgnoreCase) || (i.DisplayValue ?? "").Contains($"({code})", StringComparison.OrdinalIgnoreCase)));
                if (byCode.Count == 1) return accept(byCode[0], out id);
            }

            //Label of the value, ignoring the case, the accents and the code of the display value: e.g. 'Name' for 'Name (code)'.
            //Not when the value has a code that does not match: 'Name (99)' is not 'Name (1)'.
            var normalizedValue = NormalizeLabel(value);
            List<MetaEV> sameLabel() => code != null ? new List<MetaEV>() : distinct(candidates.Where(i => NormalizeLabel(LabelWithoutCode(i.DisplayRestriction)) == normalizedValue || NormalizeLabel(i.DisplayRestriction) == normalizedValue));
            //Values having the label typed. List filtered by the database: the values known (shared list, rows limited by each search) may not hold
            //all the values having this label, so they are completed by a search with their own label (e.g. 'Name-With-Dashes' for 'Name With Dashes'):
            //a single value is confirmed, the list of an ambiguous label is complete
            string acceptLabel(List<MetaEV> equalValues, out string resultId)
            {
                resultId = null;
                if (equalValues.Count > 0 && enumRE.HasDynamicDisplay)
                {
                    var ownLabel = LabelWithoutCode(equalValues[0].DisplayRestriction);
                    if (!string.IsNullOrEmpty(ownLabel) && !searched.Contains(ownLabel))
                    {
                        addCandidates(search(ownLabel) ?? new List<MetaEV>());
                        equalValues = sameLabel();
                    }
                }
                if (equalValues.Count == 1) return accept(equalValues[0], out resultId);
                return ambiguous(equalValues, " (e.g. by its department or postal code)");
            }
            var equals = sameLabel();
            if (equals.Count > 0) return acceptLabel(equals, out id);

            //The code alone, without its label: the value whose display value ends with this code in parentheses, e.g. '59' for 'Name (59)'
            //when the identifier of the list is the name
            if (code == null)
            {
                var byCodeOnly = FindByCodeInParentheses(candidates, value);
                if (byCodeOnly.Count == 1) return accept(byCodeOnly[0], out id);
                if (byCodeOnly.Count > 1) return ambiguous(byCodeOnly, "");
            }

            //List loaded on demand: an identifier not yet loaded is loaded, it must exist (an unknown value would give no row without message)
            if (enumRE.IsLoadOnDemand)
            {
                enumRE.EnsureValues(new List<string>() { value });
                var loaded = enumRE.Values.FirstOrDefault(i => i.Id == value);
                if (loaded != null) return accept(loaded, out id);
            }

            //Values close to the one typed. List filtered by the database: searches with shorter texts to get candidates, e.g. with the first words
            //('CA Versailles Grand Parc' for 'CA Versailles Grand Parc (C.A.V.G.P.)'), each word alone, the longest first ('Palais' for
            //'Saint Palais sur Mer' typed without the dashes of 'Saint-Palais-sur-Mer', the first word being too common to find the value within
            //the rows returned by the search), the beginning ('Thionvil' for the misspelled 'Thionvile', 'Val' for 'Valance'), without the first
            //character, until a value equal or almost equal to the label typed is found
            if (enumRE.HasDynamicDisplay)
            {
                var minLength = Math.Max(enumRE.FilterChars, 3);
                var shorter = (code != null ? label : value).Trim();
                var normalizedShorter = NormalizeLabel(LabelWithoutCode(shorter));
                var words = shorter.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                var texts = new List<string>();
                for (int i = words.Count; i > 0; i--) texts.Add(string.Join(" ", words.Take(i)));
                var singleWords = Regex.Split(shorter, @"[^\p{L}\p{N}]+").Where(i => i.Length > 0).ToList();
                if (singleWords.Count > 1) texts.AddRange(singleWords.OrderByDescending(i => i.Length));
                //Texts made of whole words: always searched. A value almost equal to the label typed (e.g. 'Saint-Marcan' for 'Saint Martin', found
                //by the search of 'Saint') stops only the searches with a truncated text, the value asked may be found by another word
                var wholeWordTexts = new HashSet<string>(texts, StringComparer.OrdinalIgnoreCase);
                foreach (var length in new[] { shorter.Length - 1, shorter.Length - 2, shorter.Length - 3, shorter.Length - 4, Math.Min(4, shorter.Length - 1), minLength })
                {
                    if (length >= minLength && length < shorter.Length) texts.Add(shorter.Substring(0, length));
                }
                if (shorter.Length - 1 >= minLength) texts.Add(shorter.Substring(1));
                foreach (var text in texts.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (text.Length < minLength || searched.Contains(text)) continue;
                    if (!wholeWordTexts.Contains(text) && candidates.Any(i => CloseTier(NormalizeLabel(LabelWithoutCode(i.DisplayRestriction)), normalizedShorter, out _) <= 1)) break;
                    var results = search(text);
                    if (results == null) break;
                    //The value is a display value of the list that the search does not find as a whole, e.g. 'Name (code)' when the SQL
                    //searches the name or the code: the display value found with the shorter text is the value asked
                    var exact = distinct(results.Where(isDisplay));
                    if (exact.Count == 1) return accept(exact[0], out id);
                    addCandidates(results);
                    //Label differing by the accents or the punctuation only, e.g. 'Saint Etienne' for 'Saint-Étienne (code)'
                    equals = sameLabel();
                    if (equals.Count > 0) return acceptLabel(equals, out id);
                }
            }

            //The closest first (e.g. 'Rennes (35238)' before 'Brennes (52070)' for 'Renne'): the search returns the values in the order of the SQL
            var close = CloseValues(candidates, i => i.DisplayRestriction, value).Take(10).ToList();
            var closeText = close.Count > 0 ? $" Close values: {string.Join(", ", close.Select(i => $"'{i.DisplayRestriction}' (id {i.Id})"))}." : "";
            //A search failed: the value may be in the list
            if (searchException != null)
                return $"Error: the value '{value}' was not found in the list of '{name}', but a search of the list failed ({searchException.Message}): the value may exist. Check the value or call the tool again later." + closeText;
            //No close value in a list loaded as a whole: show some values, so the format expected is seen (e.g. names and not codes)
            var sample = close.Count == 0 && !enumRE.HasDynamicDisplay && candidates.Count > 0
                ? $" The list has {candidates.Count} values, e.g. {string.Join(", ", candidates.Take(10).Select(i => $"'{i.DisplayRestriction}' (id {i.Id})"))}."
                : "";
            return $"Error: the value '{value}' is not in the list of '{name}'. Pass an identifier or a display value of the list." + closeText + sample;
        }

        #endregion

        #region Web schedules

        /// <summary>
        /// Tool report_configure_schedule for a user having web schedules: adds, updates or deletes a schedule of the user, stored in his personal folder as those created
        /// from the Web Report Server (see <see cref="SealSchedule.IsWebSchedule"/>): the schedule holds its output, the report file is not modified. Returns the tool result.
        /// </summary>
        public static string ConfigureWebSchedule(AIToolConfiguration tool, Report report, string path)
        {
            var user = tool.CurrentToolCall.SecurityContext;
            var args = JsonDocument.Parse(tool.CurrentToolCall.Arguments).RootElement;
            var scheduleGuid = getText(args, "schedule_guid");
            var scheduleName = getText(args, "schedule_name");
            var schedules = SealSchedule.LoadWebSchedules(user);

            SealSchedule schedule = null;
            if (!string.IsNullOrEmpty(scheduleGuid))
            {
                schedule = schedules.FirstOrDefault(i => string.Equals(i.GUID, scheduleGuid, StringComparison.OrdinalIgnoreCase));
                if (schedule == null) return $"Error: no schedule with GUID '{scheduleGuid}' found.";
            }

            if (string.Equals(getText(args, "action"), "delete", StringComparison.OrdinalIgnoreCase))
            {
                if (schedule == null && !string.IsNullOrEmpty(scheduleName)) schedule = schedules.FirstOrDefault(i => i.ReportGUID == report.GUID && string.Equals(i.Name, scheduleName, StringComparison.OrdinalIgnoreCase));
                if (schedule == null) return string.IsNullOrEmpty(scheduleName) ? "Error: provide schedule_guid (preferred) or schedule_name to delete a schedule." : $"No schedule named '{scheduleName}' found on '{path}'.";
                FileHelper.DeleteFile(schedule.FilePath);
                Audit.LogAudit(AuditType.EventServer, user, schedule.WebPath, $"Web schedule '{schedule.Name}' deleted by an AI agent");
                return $"Schedule '{schedule.Name}' (scheduleGUID='{schedule.GUID}') removed from the schedules of the user.";
            }

            if (!user.HasFolderRight(Path.GetDirectoryName(report.FilePath), (int)FolderRight.Schedule)) return $"Error: no right to schedule '{path}'.";
            if (schedule != null && schedule.ReportGUID != report.GUID) return $"Error: the schedule '{schedule.Name}' does not belong to '{path}'.";

            bool isNew = schedule == null;
            if (isNew) schedule = new SealSchedule() { GUID = Guid.NewGuid().ToString(), Enabled = true, Output = new WebScheduleOutput() };
            if (!string.IsNullOrEmpty(scheduleName)) schedule.Name = scheduleName;
            else if (isNew) schedule.Name = report.ExecutionName;

            var error = setWebScheduleRecurrence(schedule, args, isNew) ?? setWebScheduleOutput(tool, report, schedule.Output, args, isNew);
            if (error != null) return error;

            var repository = report.Repository;
            var personalFolder = repository.GetPersonalFolder(user);
            var webPath = report.FilePath.StartsWith(personalFolder, StringComparison.OrdinalIgnoreCase) ? SWIFolder.GetPersonalRoot() + report.FilePath.Substring(personalFolder.Length) : report.FilePath.Substring(repository.ReportsFolder.Length);
            schedule.SetWebOwner(user, report, webPath);

            var refusal = repository.Configuration.CheckSchedule(report, schedule, ScheduleCheckMoment.Save, user, isNew);
            if (refusal != null) return $"Error: {refusal}";

            schedule.SaveWebSchedule(user);
            Audit.LogAudit(AuditType.EventServer, user, webPath, $"Web schedule '{schedule.Name}' {(isNew ? "created" : "updated")} by an AI agent");
            return $"Schedule {(isNew ? "added to" : "updated in")} the schedules of the user (visible in 'My schedules'), the report file is not modified. {DescribeWebSchedule(schedule)}";
        }

        /// <summary>
        /// Description of a web schedule for an AI agent
        /// </summary>
        public static string DescribeWebSchedule(SealSchedule schedule)
        {
            var output = schedule.Output;
            var destination = !string.IsNullOrEmpty(output.EmailTo) ? $"email to='{output.EmailTo}'" : $"folder='{output.FolderPath}', file='{output.FileName}'";
            return $"Schedule '{schedule.Name}' (scheduleGUID='{schedule.GUID}'): type={schedule.Type}, start={schedule.Start:yyyy-MM-dd HH:mm}, next execution={schedule.NextExecution:yyyy-MM-dd HH:mm}, enabled={schedule.Enabled}, format={output.Format}, {destination}";
        }

        /// <summary>
        /// E-mail address of a user: the e-mail set during the login, otherwise the login name if it is an e-mail address, otherwise null
        /// </summary>
        public static string GetUserEmail(SecurityUser user)
        {
            if (user == null) return null;
            if (!string.IsNullOrWhiteSpace(user.Email)) return user.Email.Trim();
            var login = user.WebUserName?.Trim();
            return !string.IsNullOrEmpty(login) && login.Contains('@') && !login.Contains(' ') ? login : null;
        }

        static string getText(JsonElement args, string name)
        {
            return args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        static int[] getNumbers(JsonElement args, string name, int min, int max)
        {
            if (!args.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array) return new int[0];
            return value.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Number).Select(i => i.GetInt32()).Where(i => i >= min && i <= max).Distinct().ToArray();
        }

        /// <summary>
        /// Set the recurrence of a web schedule from the arguments of the tool, the current recurrence is kept for an update without type. Returns an error or null.
        /// </summary>
        static string setWebScheduleRecurrence(SealSchedule schedule, JsonElement args, bool isNew)
        {
            var type = getText(args, "type");
            var startText = getText(args, "start_datetime");
            if (isNew && string.IsNullOrEmpty(type)) return "Error: 'type' is required for action=configure.";
            if (isNew && string.IsNullOrEmpty(startText)) return "Error: 'start_datetime' is required for action=configure.";
            if (!string.IsNullOrEmpty(startText))
            {
                if (!DateTime.TryParse(startText, out DateTime start)) return $"Error: cannot parse start_datetime '{startText}'. Use ISO 8601 (e.g. 2025-06-01T07:00:00).";
                schedule.Start = start;
            }
            if (!string.IsNullOrEmpty(type))
            {
                switch (type.ToLowerInvariant())
                {
                    case "daily": schedule.Type = TriggerType.Daily; break;
                    case "weekly": schedule.Type = TriggerType.Weekly; break;
                    case "monthly": schedule.Type = TriggerType.Monthly; break;
                    case "once": schedule.Type = TriggerType.Time; break;
                    default: return $"Error: unknown type '{type}'. Use daily, weekly, monthly or once.";
                }
            }

            var weekdays = getNumbers(args, "weekdays", 0, 6);
            var months = getNumbers(args, "months", 1, 12);
            var days = getNumbers(args, "days", 1, 32);
            if (weekdays.Length > 0) schedule.Weekdays = weekdays;
            else if (isNew) schedule.Weekdays = new int[] { (int)schedule.Start.DayOfWeek };
            if (months.Length > 0) schedule.Months = months;
            if (days.Length > 0) schedule.Days = days;
            else if (isNew) schedule.Days = new int[] { schedule.Start.Day };
            if (schedule.Type == TriggerType.Daily && args.TryGetProperty("days_interval", out var interval) && interval.ValueKind == JsonValueKind.Number)
            {
                if (interval.GetInt32() < 1) return "Error: days_interval must be greater than 0.";
                schedule.DaysInterval = interval.GetInt32();
            }
            schedule.CalculateNextExecution();
            return null;
        }

        /// <summary>
        /// Set the output of a web schedule from the arguments of the tool, the current output is kept for an update without output argument. Returns an error or null.
        /// </summary>
        static string setWebScheduleOutput(AIToolConfiguration tool, Report report, WebScheduleOutput output, JsonElement args, bool isNew)
        {
            var user = tool.CurrentToolCall.SecurityContext;
            var repository = report.Repository;
            var devices = tool.GetAvailableDevices().ToList();
            var outputGuid = getText(args, "output_guid");

            //Output of the report given: it is copied in the schedule
            if (!string.IsNullOrEmpty(outputGuid))
            {
                var reportOutput = report.Outputs.FirstOrDefault(i => string.Equals(i.GUID, outputGuid, StringComparison.OrdinalIgnoreCase));
                if (reportOutput == null) return $"Error: no output with GUID '{outputGuid}' found on the report.";
                var outputDevice = devices.FirstOrDefault(i => i.GUID == reportOutput.OutputDeviceGUID);
                if (outputDevice == null) return "Error: the device of this output is not allowed by your security.";
                output.DeviceGUID = outputDevice.GUID;
                output.Format = reportOutput.Format;
                output.FolderPath = reportOutput.FolderPath;
                output.FileName = reportOutput.FileName;
                output.EmailTo = reportOutput.EmailTo;
                output.EmailCC = reportOutput.EmailCC;
                output.EmailBCC = reportOutput.EmailBCC;
                output.EmailSubject = reportOutput.EmailSubject;
                output.EmailBody = reportOutput.EmailBody;
                output.EmailHtmlBody = reportOutput.EmailHtmlBody;
                output.ZipResult = reportOutput.ZipResult;
                output.ZipPassword = reportOutput.ZipPassword;
                output.CancelIfNoRecords = reportOutput.CancelIfNoRecords;
                if (outputDevice is OutputFolderDevice && !user.HasFolderRight(repository.ReplaceRepositoryKeyword(output.FolderPath).TrimEnd(Path.DirectorySeparatorChar), (int)FolderRight.Edit)) return $"Error: no write access to folder '{output.FolderPath}'.";
                return null;
            }

            var outputArguments = new string[] { "device_name", "folder_path", "file_name", "output_format", "email_to", "email_cc", "email_bcc", "email_subject", "email_body", "email_html_body" };
            if (!isNew && !outputArguments.Any(i => args.TryGetProperty(i, out _))) return null;

            var deviceName = getText(args, "device_name");
            var emailTo = getText(args, "email_to");
            OutputDevice device;
            if (!string.IsNullOrEmpty(deviceName)) device = devices.FirstOrDefault(i => string.Equals(i.Name, deviceName, StringComparison.OrdinalIgnoreCase));
            else if (!isNew && string.IsNullOrEmpty(emailTo)) device = devices.FirstOrDefault(i => i.GUID == output.DeviceGUID);
            else if (!string.IsNullOrEmpty(emailTo)) device = devices.OfType<OutputEmailDevice>().FirstOrDefault();
            else device = devices.OfType<OutputFolderDevice>().FirstOrDefault() ?? devices.FirstOrDefault();
            if (device == null) return string.IsNullOrEmpty(deviceName) ? "Error: no output device available (none configured in the repository or allowed by your security)." : $"Error: no device named '{deviceName}' available (not found or not allowed by your security).";
            output.DeviceGUID = device.GUID;

            var format = getText(args, "output_format");
            if (!string.IsNullOrEmpty(format))
            {
                if (!Enum.TryParse(format, true, out ReportFormat reportFormat) || !repository.ResultAllowedFormats.Contains(reportFormat)) return $"Error: the format '{format}' is not allowed. Allowed formats: {string.Join(", ", repository.ResultAllowedFormats)}.";
                output.Format = reportFormat;
            }
            else if (isNew) output.Format = repository.ResultAllowedFormats.Contains(report.Format) ? report.Format : repository.ResultAllowedFormats.FirstOrDefault();

            if (device is OutputEmailDevice)
            {
                output.EmailTo = emailTo ?? output.EmailTo;
                //By default, the schedule of the user is sent to the user
                if (string.IsNullOrWhiteSpace(output.EmailTo)) output.EmailTo = GetUserEmail(user);
                if (string.IsNullOrWhiteSpace(output.EmailTo)) return "Error: email_to is required for an email device (no e-mail address is known for the current user).";
                output.EmailCC = getText(args, "email_cc") ?? output.EmailCC;
                output.EmailBCC = getText(args, "email_bcc") ?? output.EmailBCC;
                output.EmailSubject = getText(args, "email_subject") ?? output.EmailSubject;
                output.EmailBody = getText(args, "email_body") ?? output.EmailBody;
                if (args.TryGetProperty("email_html_body", out var htmlBody) && htmlBody.ValueKind != JsonValueKind.String) output.EmailHtmlBody = htmlBody.ValueKind == JsonValueKind.True;
                output.FolderPath = null;
                output.FileName = null;
                return null;
            }

            output.EmailTo = output.EmailCC = output.EmailBCC = output.EmailSubject = output.EmailBody = null;
            output.EmailHtmlBody = false;
            var fileName = getText(args, "file_name");
            if (!string.IsNullOrEmpty(fileName)) output.FileName = fileName.Trim();
            else if (string.IsNullOrEmpty(output.FileName)) output.FileName = Repository.SealReportDisplayNameKeyword;
            if (output.FileName.IndexOfAny(new char[] { '\\', '/' }) >= 0 || output.FileName.Contains("..")) return $"Error: the file name '{output.FileName}' is invalid.";
            try
            {
                string.Format(output.FileName, DateTime.Now);
            }
            catch
            {
                return $"Error: the format of the execution date in the file name '{output.FileName}' is invalid.";
            }

            var folderPath = getText(args, "folder_path");
            if (device is OutputFolderDevice)
            {
                if (!string.IsNullOrEmpty(folderPath)) output.FolderPath = getWebScheduleFolder(repository, user, folderPath);
                else if (isNew || string.IsNullOrEmpty(output.FolderPath))
                {
                    //Same folder as the report if the user can write there, otherwise his personal folder
                    var reportFolder = Path.GetDirectoryName(report.FilePath);
                    output.FolderPath = getWebScheduleFolder(repository, user, user.HasFolderRight(reportFolder, (int)FolderRight.Edit) ? reportFolder : repository.GetPersonalFolder(user));
                }
                if (output.FolderPath == null || !user.HasFolderRight(repository.ReplaceRepositoryKeyword(output.FolderPath).TrimEnd(Path.DirectorySeparatorChar), (int)FolderRight.Edit)) return $"Error: no write access to folder '{folderPath}'.";
            }
            else
            {
                var directories = (device is OutputFileServerDevice fileServer && !string.IsNullOrEmpty(fileServer.Directories)) ? fileServer.DirectoriesArray
                    : (device is OutputSharePointDevice sharePoint && !string.IsNullOrEmpty(sharePoint.Directories)) ? sharePoint.DirectoriesArray : null;
                if (!string.IsNullOrEmpty(folderPath)) output.FolderPath = folderPath;
                else if (string.IsNullOrEmpty(output.FolderPath)) output.FolderPath = directories != null ? directories.FirstOrDefault() : "/";
                if (directories != null && !directories.Contains(output.FolderPath)) return $"Error: the directory '{output.FolderPath}' is not allowed for this device. Allowed directories: {string.Join(", ", directories)}.";
            }
            return null;
        }

        /// <summary>
        /// Folder of a Folder device output with the repository keywords, from a display path (Personal, Personal\sub, Reports\sub) or a physical path. Null if the folder is outside the reports and the personal folder of the user.
        /// </summary>
        static string getWebScheduleFolder(Repository repository, SecurityUser user, string folderPath)
        {
            var personalFolder = repository.GetPersonalFolder(user);
            var path = FileHelper.ConvertOSFilePath(repository.ReplaceRepositoryKeyword(folderPath)).TrimEnd(Path.DirectorySeparatorChar);
            if (string.Equals(path, "Personal", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Personal" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                var sub = path.Substring("Personal".Length).TrimStart(Path.DirectorySeparatorChar);
                var userName = Path.GetFileName(personalFolder.TrimEnd(Path.DirectorySeparatorChar));
                if (string.Equals(sub, userName, StringComparison.OrdinalIgnoreCase)) sub = "";
                else if (sub.StartsWith(userName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) sub = sub.Substring(userName.Length + 1);
                path = sub == "" ? personalFolder : Path.Combine(personalFolder, sub);
            }
            else if (string.Equals(path, "Reports", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Reports" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                path = repository.ReportsFolder + path.Substring("Reports".Length);
            }
            if (!Path.IsPathRooted(path)) return null;
            path = Path.GetFullPath(path);
            if (path.StartsWith(repository.PersonalFolder, StringComparison.OrdinalIgnoreCase)) return Repository.SealPersonalRepositoryKeyword + path.Substring(repository.PersonalFolder.Length);
            if (path.StartsWith(repository.ReportsFolder, StringComparison.OrdinalIgnoreCase)) return Repository.SealReportsRepositoryKeyword + path.Substring(repository.ReportsFolder.Length);
            return null;
        }

        #endregion
    }
}
