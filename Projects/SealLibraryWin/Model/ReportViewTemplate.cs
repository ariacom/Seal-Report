//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.IO;
using Seal.Helpers;
using RazorEngine.Templating;
using System.Linq;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Seal.Model
{
    /// <summary>
    /// A ReportViewTemplate defines how a view is parsed and rendered.
    /// </summary>
    public class ReportViewTemplate
    {
        /// <summary>
        /// Name of the default template
        /// </summary>
        public const string DefaultName = "Default";
        /// <summary>
        /// Name of the Report template (root view)
        /// </summary>
        public const string ReportName = "Report";
        /// <summary>
        /// Name of the Model template
        /// </summary>
        public const string ModelName = "Model";
        /// <summary>
        /// Name of the Tab Page template
        /// </summary>
        public const string TabPageName = "Tab Page";
        /// <summary>
        /// Name of the Model Detail template
        /// </summary>
        public const string ModelDetailName = "Model Detail";
        /// <summary>
        /// Name of the Restrictions template
        /// </summary>
        public const string RestrictionsName = "Restrictions";
        /// <summary>
        /// Name of the Widget template
        /// </summary>
        public const string WidgetName = "Widget";
        /// <summary>
        /// Name of the Data Table template
        /// </summary>
        public const string DataTableName = "Data Table";
        /// <summary>
        /// Name of the Page Table template
        /// </summary>
        public const string PageTableName = "Page Table";
        /// <summary>
        /// Name of the Chart ECharts template
        /// </summary>
        public const string ChartEChartsName = "Chart Echarts";
        /// <summary>
        /// Name of the Chart JS template
        /// </summary>
        public const string ChartJSName = "Chart JS";
        /// <summary>
        /// Name of the Chart Plotly template
        /// </summary>
        public const string ChartPlotlyName = "Chart Plotly";
        /// <summary>
        /// Name of the Chart Scottplot template
        /// </summary>
        public const string ChartScottplotName = "Chart Scottplot";
        /// <summary>
        /// Name of the Gauge template
        /// </summary>
        public const string GaugeName = "Gauge";
        /// <summary>
        /// Name of the Map template
        /// </summary>
        public const string MapName = "Map";
        /// <summary>
        /// Name of the Container template
        /// </summary>
        public const string ContainerName = "Container";
        /// <summary>
        /// Name of the Container Grid Flex template
        /// </summary>
        public const string ContainerGridFlexName = "Container Grid Flex";

        /// <summary>
        /// D3 color palette as a JavaScript array, used for chart series colors
        /// </summary>
        public const string D3Colors = "['#1f77b4','#ff7f0e','#2ca02c','#d62728','#9467bd','#8c564b','#e377c2','#7f7f7f','#bcbd22','#17becf']";
        /// <summary>
        /// Google color palette as a JavaScript array, used for chart series colors
        /// </summary>
        public const string GoogleColors = "['#3366cc','#dc3912','#ff9900','#109618','#990099','#0099c6','#dd4477','#66aa00','#b82e2e','#316395','#994499','#22aa99','#aaaa11','#6633cc','#e67300','#8b0707','#651067','#329262','#5574a6','#3b3eac']";

        /// <summary>
        /// Name of the view template
        /// </summary>
        public string Name { get; set; } = "";

        /// <summary>
        /// Renderer type if the template is used for a renderer
        /// </summary>
        public string RendererType { get; set; } = "";

        /// <summary>
        /// Description
        /// </summary>
        public string Description { get; set; } = "";

        /// <summary>
        /// Current file path of the template
        /// </summary>
        public string FilePath { get; set; }

        /// <summary>
        /// Path of the configuration file for the template
        /// </summary>
        public string ConfigurationPath { get; set; }

        /// <summary>
        /// Parameters defined for the template 
        /// </summary>
        public List<Parameter> Parameters { get; set; } = new List<Parameter>();

        /// <summary>
        /// Allowed parent template names
        /// </summary>
        public List<string> ParentNames { get; set; } = new List<string>();

        /// <summary>
        /// True if the template is for a report model view
        /// </summary>
        public bool ForReportModel { get; set; } = false;

        /// <summary>
        /// True if the template must have a Model View parent 
        /// </summary>
        public bool IsModelViewChild { get; set; } = false;

        /// <summary>
        /// True if the template is for a restrictions view
        /// </summary>
        public bool IsRestrictionsView
        {
            get
            {
                return Name == RestrictionsName;
            }
        }

        /// <summary>
        /// True if the template is for a widget view
        /// </summary>
        public bool IsWidgetView
        {
            get
            {
                return Name == WidgetName;
            }
        }

        /// <summary>
        /// Additional partial templates to add to the template: Name of the partial template 
        /// </summary>
        public string[] SharedPartialTemplates = null;

        /// <summary>
        /// Text of the template
        /// </summary>
        public string Text
        {
            get
            {
                string result = "";
                try
                {
                    StreamReader sr = new StreamReader(FilePath);
                    result = sr.ReadToEnd();
                    sr.Close();
                }
                catch (Exception ex)
                {
                    Error = ex.Message;
                }
                return result;
            }
        }

        /// <summary>
        /// Current template configuration text
        /// </summary>
        public string Configuration = "";

        /// <summary>
        /// Current errors
        /// </summary>
        public string Error { get; set; } = "";

        /// <summary>
        /// List of partial templates path
        /// </summary>
        public List<string> PartialTemplatesPath { get; set; } = new List<string>();

        HashSet<string> _rawParameterNames = null;
        static readonly System.Text.RegularExpressions.Regex _valueRegex = new System.Text.RegularExpressions.Regex(@"(?:GetValue|GetValueOrDefault)\(\s*""(\w+)""|GetValueIfNotEmpty\(\s*""[^""]*""\s*,\s*""(\w+)""");
        static readonly string[] _encodingFunctions = new string[] { "Helper.ToJS(", "Helper.ToHtml(", "Helper.AddAttribute(", "view.AddAttribute(", "view.GetHtmlValue(", "HttpUtility.HtmlEncode(", "HttpUtility.JavaScriptStringEncode(" };

        static readonly System.Text.RegularExpressions.Regex _scriptRegex = new System.Text.RegularExpressions.Regex(@"<script\b.*?</script\s*>", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        //Razor expression of a script: @name... or @(...)
        static readonly System.Text.RegularExpressions.Regex _scriptExpressionRegex = new System.Text.RegularExpressions.Regex(@"@(\w[\w.]*|\([^\r\n]*)");
        static readonly System.Text.RegularExpressions.Regex _assignmentRegex = new System.Text.RegularExpressions.Regex(@"\b(\w+)\s*=(?!=)\s*([^;]*?\bGetValue(?:OrDefault)?\([^;]*);");
        //Calls whose result does not contain the value of the parameter
        static readonly string[] _testFunctions = new string[] { "string.IsNullOrEmpty(", "string.IsNullOrWhiteSpace(", "view.HasValue(" };

        static void AddValueNames(string expression, HashSet<string> names)
        {
            foreach (System.Text.RegularExpressions.Match value in _valueRegex.Matches(expression)) names.Add(value.Groups[1].Success ? value.Groups[1].Value : value.Groups[2].Value);
        }

        /// <summary>
        /// Text without the calls encoding or only testing a value
        /// </summary>
        static string RemoveEncodedCalls(string text)
        {
            foreach (var function in _encodingFunctions.Union(_testFunctions))
            {
                int index = 0;
                while ((index = text.IndexOf(function, index)) >= 0)
                {
                    int depth = 1, end = index + function.Length;
                    bool inString = false;
                    for (; end < text.Length && depth > 0; end++)
                    {
                        var c = text[end];
                        if (c == '"' && text[end - 1] != '\\') inString = !inString;
                        else if (!inString && c == '(') depth++;
                        else if (!inString && c == ')') depth--;
                    }
                    if (depth > 0) break;
                    text = text.Remove(index, end - index).Insert(index, "\"\"");
                }
            }
            return text;
        }

        /// <summary>
        /// Expressions of the @Raw(...) calls of a template text, except those entirely encoded (e.g. Raw(Helper.ToJS(...)))
        /// </summary>
        static IEnumerable<string> GetRawExpressions(string text)
        {
            int index = 0;
            while ((index = text.IndexOf("Raw(", index)) >= 0)
            {
                int start = index + 4, depth = 1, end = start;
                bool inString = false;
                for (; end < text.Length && depth > 0; end++)
                {
                    var c = text[end];
                    if (c == '"' && text[end - 1] != '\\') inString = !inString;
                    else if (!inString && c == '(') depth++;
                    else if (!inString && c == ')') depth--;
                }
                var expression = text.Substring(start, Math.Max(0, end - start - 1)).Trim();
                index = start;
                if (_encodingFunctions.Any(i => expression.StartsWith(i))) continue;
                yield return expression;
            }
        }

        /// <summary>
        /// Names of the parameters whose value is rendered without encoding by the template or its partial templates (e.g. @Raw(view.GetValue("chartjs_colors")) in a script, directly or with a variable),
        /// of the parameters written in a script without Helper.ToJS (the HTML encoding of @ does not protect a script),
        /// and of the parameters declared with a <see cref="Parameter.CodeLevel"/>: a value written by a web user or an AI Agent is code (see <see cref="ReportCodeGuard"/>).
        /// </summary>
        public HashSet<string> RawParameterNames
        {
            get
            {
                if (_rawParameterNames == null)
                {
                    var result = new HashSet<string>();
                    var paths = new List<string>() { FilePath };
                    paths.AddRange(PartialTemplatesPath);
                    if (SharedPartialTemplates != null) paths.AddRange(SharedPartialTemplates.Select(i => GetPartialTemplatePath(i)));
                    foreach (var path in paths.Where(i => !string.IsNullOrEmpty(i) && File.Exists(i)).Distinct())
                    {
                        var text = File.ReadAllText(path);
                        var scripts = _scriptRegex.Matches(text).Select(i => RemoveEncodedCalls(i.Value)).ToList();
                        var expressions = GetRawExpressions(text).Select(RemoveEncodedCalls).ToList();
                        foreach (var expression in expressions.Union(scripts)) AddValueNames(expression, result);

                        //Variables set from a parameter, then rendered without encoding
                        expressions.AddRange(scripts.SelectMany(i => _scriptExpressionRegex.Matches(i).Select(j => j.Value)));
                        foreach (System.Text.RegularExpressions.Match assignment in _assignmentRegex.Matches(text))
                        {
                            var variable = new System.Text.RegularExpressions.Regex(@"(?<![\w.""])" + assignment.Groups[1].Value + @"\b");
                            if (expressions.Any(i => variable.IsMatch(i))) AddValueNames(RemoveEncodedCalls(assignment.Groups[2].Value), result);
                        }
                    }
                    foreach (var parameter in Parameters.Where(i => i.CodeLevel > ReportCodeLevel.Metadata)) result.Add(parameter.Name);
                    _rawParameterNames = result;
                }
                return _rawParameterNames;
            }
        }

        /// <summary>
        /// Returns a partial template path from a given name
        /// </summary>
        public string GetPartialTemplatePath(string name)
        {
            return Path.Combine(Path.GetDirectoryName(FilePath), name + ".partial.cshtml");
        }

        /// <summary>
        /// Returns a partial template text from a given name
        /// </summary>
        public string GetPartialTemplateText(string name)
        {
            return File.ReadAllText(GetPartialTemplatePath(name));
        }

        /// <summary>
        /// Initialize the template from a file
        /// </summary>
        public bool Init(string path)
        {
            FilePath = path;
            _rawParameterNames = null;
            LastModification = File.GetLastWriteTime(path);
            var rawName = Path.GetFileNameWithoutExtension(path);
            //Get the name from the file name (Camel case)
            Name = Helper.DBNameToDisplayName(rawName);

            ConfigurationPath = Path.Combine(Path.GetDirectoryName(path), rawName + ".config.cshtml");
            if (!File.Exists(ConfigurationPath)) return false;

            LastConfigModification = File.GetLastWriteTime(ConfigurationPath);
            Configuration = File.ReadAllText(ConfigurationPath);
            //load partial templates related
            PartialTemplatesPath.Clear();
            foreach (var partialPath in Directory.GetFiles(Path.GetDirectoryName(path), rawName + ".*.partial.cshtml"))
            {
                PartialTemplatesPath.Add(partialPath);
            }

            IsParsed = false;
            //If no configuration, no need to parse
            if (string.IsNullOrEmpty(Configuration.Trim())) IsParsed = true;

            return true;
        }

        /// <summary>
        /// Init the parameters from the configuration
        /// </summary>
        public void InitParameters(List<Parameter> parameters, bool resetValues)
        {
            var configParameters = Parameters;
            var initialParameters = parameters.ToList();
            parameters.Clear();
            foreach (var configParameter in configParameters)
            {
                Parameter parameter = initialParameters.FirstOrDefault(i => i.Name == configParameter.Name);
                if (parameter == null) parameter = new Parameter() { Name = configParameter.Name, Value = configParameter.Value };

                parameters.Add(parameter);
                if (resetValues) parameter.Value = configParameter.Value;
                parameter.InitFromConfiguration(configParameter);
            }
        }

        /// <summary>
        /// Returns a list of ReportViewTemplate from a given folder
        /// </summary>
        public static List<ReportViewTemplate> LoadTemplates(string templateFolder)
        {
            List<ReportViewTemplate> viewTemplates = new List<ReportViewTemplate>();
            //Templates
            foreach (var path in Directory.GetFiles(templateFolder, "*.cshtml"))
            {
                if (path.EndsWith(".config.cshtml") || path.EndsWith(".partial.cshtml")) continue;
                ReportViewTemplate template = new ReportViewTemplate();
                if (template.Init(path)) viewTemplates.Add(template);
            }
            //Renderer Templates
            var renderersFolder = Path.Combine(templateFolder, "Renderers");
            var dirs = Directory.GetDirectories(renderersFolder).ToList();
            dirs.Add(renderersFolder);
            foreach (var dir in dirs)
            {
                foreach (var path in Directory.GetFiles(dir, "*.cshtml"))
                {
                    if (path.EndsWith(".config.cshtml") || path.EndsWith(".partial.cshtml")) continue;
                    ReportViewTemplate template = new ReportViewTemplate();
                    //Renderer type is directory name, except for the default renderer
                    template.RendererType = dir == renderersFolder ? "" : Path.GetFileName(dir);
                    if (template.Init(path)) viewTemplates.Add(template);
                }
            }

            if (viewTemplates.Count == 0) throw new Exception(string.Format("Unable to find View templates in the repository at {0}.\r\nCheck your installation", templateFolder));
            return viewTemplates;
        }

        /// <summary>
        /// Clear the template configuration
        /// </summary>
        public void ClearConfiguration()
        {
            Parameters.Clear();
            ParentNames.Clear();
            ForReportModel = false;
        }

        /// <summary>
        /// Flag for optimization, by default the template is not parsed... until it is used
        /// </summary>
        public bool IsParsed = false;

        /// <summary>
        /// Last modification date time
        /// </summary>
        public DateTime LastModification;

        /// <summary>
        /// Last modification of the configuration file
        /// </summary>
        public DateTime LastConfigModification;

        /// <summary>
        /// 
        /// </summary>
        DateTime LastCustomModification = DateTime.Now;

        /// <summary>
        /// True if the template or its configuration is modified
        /// </summary>
        public bool IsModified
        {
            get
            {
                return LastModification != File.GetLastWriteTime(FilePath) || LastConfigModification != File.GetLastWriteTime(ConfigurationPath);
            }
        }

        /// <summary>
        /// Parse the current configuration and initialize the parameters
        /// </summary>
        public void ParseConfiguration()
        {
            //Parse the configuration file to init the view template
            try
            {
                Error = "";
                ClearConfiguration();
                var keyName = GetType().Name;
                keyName += "_" + (!string.IsNullOrEmpty(RendererType) ? RendererType : "Main");
                keyName += "_" + Name;
                RazorHelper.CompileExecute(Configuration, this, keyName, LastModification);
                IsParsed = true;
            }
            catch (TemplateCompilationException ex)
            {
                Helper.WriteLogException($"ParseConfiguration for {Name} {RendererType}", ex);
                Error = $"Invalid template configuration for {Name} {RendererType}:" + Helper.GetExceptionMessage(ex);
            }
            catch (Exception ex)
            {
                Helper.WriteLogException($"ParseConfiguration for {Name} {RendererType}", ex);
                Error = $"Invalid template configuration for {Name} {RendererType}:" + string.Format("Unexpected error got when parsing template configuration.\r\n{0}", ex.Message);
            }
        }

        /// <summary>
        /// Sample values proposed for the CSS parameter of the Container Grid Flex template (format 'value|description')
        /// </summary>
        public static string[] GridFlexContainerParameterSample = new string[] {
            "display:flex;\r\nflex-flow:row wrap;|Flex row in a single line with wrapping.",
            "display:flex;\r\nflex-flow:column;width:50%;|Flex column in a single column of 50%",
            "display:flex;\r\nflex-flow:row nowrap;\r\njustify-content:flex-start;\r\nalign-items:stretch;\r\nalign-content:stretch;|Flex: Full options",
            "display:grid;\r\ngrid-template-columns:1fr 1fr 1fr;|Grid with 3 columns with the same size",
            "display:grid;\r\ngrid-template-columns:auto auto;|Grid with 2 columns with automatic size",
            "display:grid;\r\ngrid-template-columns:40% 30% 30%;|Grid with 3 columns with specific sizes",
            "display:grid;\r\ngrid-template-areas:'myArea myArea .';|Grid: Areas definition for a 3 columns grid (requires the configuartion of 'grid-area' in the items)",
            "display:grid;\r\ngrid-template-columns:1fr\r\njustify-content:center;\r\nalign-content:center;|Grid: Full options",
        };

        /// <summary>
        /// Sample values proposed for the CSS parameter of the items of a Container Grid Flex template (format 'value|description')
        /// </summary>
        public static string[] GridFlexItemParameterSample = new string[] {
            "width:50%;\r\nwidth:50%;|Flex: If container is flex-flow:row, the view1 and view2 have the same size on the first row",
            "flex:2;\r\nflex:1;\r\nflex:1;|Flex: If container is flex-flow:row, the view1, view2 and view3 have different sizes on the first row",
            "order:0; flex-grow:0; flex-shrink:1; flex-basis:fit-content align-self:center;|Flex: Full options",
            "grid-column: 1 / 5;\r\ngrid-column: 1 / span 3;|Grid: Item1 starts on column 1 and ends before column 5. Item2 starts on column 1 and spans 3 columns",
            "grid-row: 1 / 4;\r\ngrid-row: 1 / span 2;|Grid: Item1 starts on row-line 1 and ends on row-line 4. Item2 starts on row 1 and spans 2 rows",
            "grid-area: 1 / 2 / 5 / 6;|Grid: Starts on row-line 1 and column-line 2, and ends on row-line 5 and column line 6",
            "grid-area: 2 / 1 / span 2 / span 3;|Grid: Starts on row-line 2 and column-line 1, and spans 2 rows and 3 columns",
            "grid-area: myArea;|Grid: Item1 gets the name 'myArea' from the grid-template-areas of the container",
            "grid-column:1/5; grid-row:1/4; justify-self:center; align-self:start;|Grid: Full options",
        };

    }
}

