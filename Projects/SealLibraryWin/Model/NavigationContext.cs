//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Seal.Helpers;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Web;
using Microsoft.AspNetCore.Http;

namespace Seal.Model
{
    /// <summary>
    /// Class to perform the navigation (sub-report or drill)
    /// </summary>
    public class NavigationContext
    {
        /// <summary>
        /// Current navigations done, indexed by the report execution GUID
        /// </summary>
        public Dictionary<string, Navigation> Navigations = new Dictionary<string, Navigation>();

        /// <summary>
        /// Process a navigation (sub-report or drill) and returns the new report execution
        /// </summary>
        public ReportExecution Navigate(string navigation, ReportExecution execution, bool newWindow)
        {
            //The navigation comes from the POST: it must have been issued in the result of the current report
            if (!execution.Report.IsNavigationAllowed(navigation)) throw new Exception("Error: invalid navigation");

            var rootReport = execution.RootReport;
            var parameters = HttpUtility.ParseQueryString(navigation);
            string reportPath = parameters.Get("rpa"); //For subreports
            string executionGuid = parameters.Get("exe"); //For drill

            Report newReport = null;
            string destLabel = "", srcRestriction = "";
            Navigation previousNav = null;

            if (!newWindow)
            {
                //Check if the same navigation with the same execution GUID occured
                previousNav = Navigations.Values.FirstOrDefault(i => i.Execution.NavigationParameter == navigation && i.Execution.RootReport.ExecutionGUID == rootReport.ExecutionGUID);
                if (previousNav != null) newReport = previousNav.Execution.Report;

                if (Navigations.Count(i => i.Value.Execution.RootReport.ExecutionGUID == rootReport.ExecutionGUID) == 1)
                {
                    //For the first navigation, we update the JS file in the result to show up the button
                    string html = File.ReadAllText(rootReport.ResultFilePath);
                    html = html.Replace("var _hasNavigation = false;/*SRKW do not modify*/", "var _hasNavigation = true;");
                    rootReport.ResultFilePath = Helpers.FileHelper.GetUniqueFileName(rootReport.ResultFilePath);
                    File.WriteAllText(rootReport.ResultFilePath, html, System.Text.Encoding.UTF8);
                    rootReport.IsNavigating = true;
                    rootReport.HasNavigation = true;
                    Navigations.First(i => i.Value.Execution.RootReport.ExecutionGUID == rootReport.ExecutionGUID).Value.Link.Href = rootReport.ExecutionGUID;
                }
            }

            if (!string.IsNullOrEmpty(reportPath))
            {
                //Sub-Report
                if (newReport == null)
                {
                    string path = GetSubReportPath(reportPath, rootReport.Repository);
                    if (!FileHelper.IsReportFile(path)) throw new Exception("Error: invalid path");
                    if (execution.Report.SecurityContext != null && !execution.Report.SecurityContext.CanExecuteNavigationReport(path)) throw new Exception("Error: no right to execute this sub-report");
                    newReport = Report.LoadFromFile(path, rootReport.Repository);
                    newReport.CurrentViewGUID = newReport.ViewGUID;

                    int index = 1;
                    while (true)
                    {
                        string res = parameters.Get("res" + index.ToString());
                        string val = parameters.Get("val" + index.ToString());
                        if (string.IsNullOrEmpty(res) || string.IsNullOrEmpty(val)) break;
                        foreach (var model in newReport.Models)
                        {
                            foreach (var restriction in model.Restrictions.Where(i => i.MetaColumnGUID == res))
                            {
                                restriction.SetNavigationValue(val);
                                srcRestriction = restriction.GeNavigationDisplayValue();
                            }
                        }
                        index++;
                    }
                    //Get display value
                    string dis = parameters.Get("dis");
                    if (!string.IsNullOrEmpty(dis)) srcRestriction = HttpUtility.HtmlDecode(dis);
                }
            }
            else if (!string.IsNullOrEmpty(executionGuid))
            {
                //Drill
                if (newReport == null)
                {
                    newReport = Navigations[executionGuid].Execution.Report.Clone();
                    newReport.ExecutionGUID = Guid.NewGuid().ToString();

                    //Set view    
                    newReport.CurrentViewGUID = execution.Report.CurrentViewGUID;
                    //Set Navigation view if specified
                    string viewGUID = parameters.Get("view");
                    if (!string.IsNullOrEmpty(viewGUID) && newReport.Views.Exists(i => i.GUID == viewGUID)) newReport.CurrentViewGUID = viewGUID;

                    string src = parameters.Get("src");
                    string dst = parameters.Get("dst");
                    string val = parameters.Get("val");
                    newReport.DrillParents.Add(src);

                    foreach (var model in newReport.Models)
                    {
                        drillModel(model, src, dst, val, ref destLabel, ref srcRestriction, newReport, rootReport);

                        if (model.IsLINQ)
                        {
                            //Handle restriction also for the sub-models
                            foreach (var subModel in model.LINQSubModels) drillModel(subModel, src, dst, val, ref destLabel, ref srcRestriction, newReport, rootReport);
                        }
                    }
                }
            }

            if (newReport == null) throw new Exception("Invalid Navigation");

            newReport.WebUrl = rootReport.WebUrl;
            newReport.ForceShowErrorMessages = rootReport.ForceShowErrorMessages;
            newReport.IsNavigating = true;
            newReport.FromNavigation = true;
            if (!newWindow) newReport.HasNavigation = true;
            newReport.ExecutionView.InitParameters(false);
            newReport.ExecutionView.SetParameter(Parameter.ForceExecutionParameter, true);

            if (previousNav == null)
            {
                //Not the DisplayName: it is executed when it starts with '@', and the name of the file or the values of the result are not scripts
                if (!string.IsNullOrEmpty(srcRestriction)) newReport.NavigationName = string.Format("{0} > {1}", newReport.ExecutionName, srcRestriction);
                else
                {
                    var navigationName = newReport.ExecutionName;
                    if (!string.IsNullOrEmpty(destLabel)) navigationName += string.Format(" < {0}", destLabel);
                    newReport.NavigationName = navigationName;
                }
            }
            return new ReportExecution() { NavigationParameter = navigation, Report = newReport, RootReport = rootReport };
        }

        /// <summary>
        /// Returns the full path of the report of a sub-report link ('rpa' parameter: path with the repository keyword, or relative to the 'Reports' folder).
        /// The path must be located in the repository, otherwise an exception is thrown.
        /// </summary>
        public static string GetSubReportPath(string reportPath, Repository repository)
        {
            if (string.IsNullOrEmpty(reportPath)) return null;
            string path = FileHelper.ConvertOSFilePath(reportPath.Replace(Repository.SealRepositoryKeyword, repository.RepositoryPath));
            //A path not fully qualified is relative to the Reports folder (on Linux, '/Folder/x.srex' outside the repository is relative as well)
            if (!Path.IsPathFullyQualified(path) || (path.StartsWith(Path.DirectorySeparatorChar) && !isInRepository(path, repository))) path = getReportsFolderPath(path, repository);
            if (!isInRepository(path, repository)) throw new Exception("Error: invalid path");
            return Path.GetFullPath(path);
        }

        /// <summary>
        /// Returns the full path of the report of a report execution link (path relative to the 'Reports' folder).
        /// The path must be located in the 'Reports' folder, otherwise an exception is thrown.
        /// </summary>
        public static string GetReportExecutionPath(string reportPath, Repository repository)
        {
            if (string.IsNullOrEmpty(reportPath)) return null;
            reportPath = FileHelper.ConvertOSFilePath(reportPath);
            //A drive or UNC path is refused; a path starting with the separator is relative to the Reports folder ('\Folder\x.srex' on Windows, '/Folder/x.srex' on Linux where it is fully qualified)
            if (Path.IsPathFullyQualified(reportPath) && !(reportPath.StartsWith(Path.DirectorySeparatorChar) && Path.DirectorySeparatorChar == '/')) throw new Exception("Error: invalid path");
            string path = getReportsFolderPath(reportPath, repository);
            var reportsFolder = Path.GetFullPath(repository.ReportsFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(path).StartsWith(reportsFolder, StringComparison.OrdinalIgnoreCase)) throw new Exception("Error: invalid path");
            return Path.GetFullPath(path);
        }

        static string getReportsFolderPath(string path, Repository repository)
        {
            return repository.ReportsFolder + (path.StartsWith(Path.DirectorySeparatorChar.ToString()) ? "" : Path.DirectorySeparatorChar.ToString()) + path;
        }

        static bool isInRepository(string path, Repository repository)
        {
            if (!Path.IsPathFullyQualified(path)) return false;
            var root = Path.GetFullPath(repository.RepositoryPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Execute the navigation script of a link (cell or report navigation script) and returns the script result
        /// </summary>
        public string NavigateScript(string navigation, Report report, NameValueCollection parameters, HttpRequest request = null)
        {
            var linkGUID = navigation.Substring(3);
            var result = "";
            if (report.NavigationLinks.ContainsKey(linkGUID))
            {
                var link = report.NavigationLinks[linkGUID];
                link.Parameters = parameters;
                link.Request = request;
                if (link.ScriptHandler != null) //Handler registered by a view or an extension
                {
                    result = link.ScriptHandler(link);
                }
                else if (link.Cell != null && link.Cell.Element != null) //Cell navigation script
                {
                    RazorHelper.CompileExecute(link.Cell.Element.NavigationScript, link);
                    result = link.ScriptResult;
                }
                else if (link.Cell == null && link.Report != null) //Report navigation script
                {
                    RazorHelper.CompileExecute(link.Report.NavigationScript, link);
                    result = link.ScriptResult;
                }
            }
            return result;
        }

        /// <summary>
        /// Register a navigation for a report execution
        /// </summary>
        public void SetNavigation(ReportExecution execution)
        {
            Navigation navigation = null;
            if (!Navigations.ContainsKey(execution.Report.ExecutionGUID))
            {
                navigation = new Navigation() { Execution = execution };
                Navigations.Add(execution.Report.ExecutionGUID, navigation);
            }
            else
            {
                navigation = Navigations[execution.Report.ExecutionGUID];
            }

            navigation.Link = new NavigationLink()
            {
                Type = NavigationType.SubReport,
                Text = execution.Report.ExecutionName
            };
            navigation.Link.Href = execution.Report.ExecutionGUID;

            //set root report here
            if (execution.RootReport == null) execution.RootReport = execution.Report;
        }

        /// <summary>
        /// Returns the HTML list items of the navigation links for a root report
        /// </summary>
        public string GetNavigationLinksHTML(Report rootReport)
        {
            string links = "";
            foreach (var navigation in Navigations.Values.Where(i => i.Execution.RootReport.ExecutionGUID == rootReport.ExecutionGUID))
            {
                if (!string.IsNullOrEmpty(navigation.Execution.Report.WebUrl)) 
                {
                    //Execution from Web
                    links += string.Format("<li><a class='dropdown-item' href='#' execution_guid='{0}'>{1}</a></li>", HttpUtility.HtmlEncode(navigation.Link.Href), HttpUtility.HtmlEncode(navigation.Link.Text));
                }
                else
                {
                    links += string.Format("<li><a class='dropdown-item' href='{0}'>{1}</a></li>", HttpUtility.HtmlEncode(navigation.Execution.Report.ResultFilePath), HttpUtility.HtmlEncode(navigation.Link.Text));
                }
            }
            return links;
        }

        void changeElementGUID(ReportElement element, string newGUID, ReportView view)
        {
            string initialLabel = element.DisplayNameEl;
            var initialNames = new List<string>() { element.DisplayNameEl, element.DisplayNameElTranslated };
            if (element.MetaColumn != null) initialNames.AddRange(new string[] { element.MetaColumn.ColumnName, element.MetaColumn.Name });
            element.ChangeColumnGUID(newGUID);
            //Map view: the columns are referenced by their name
            foreach (var paramName in new string[] { "map_latitude", "map_longitude", "map_label", "map_color_column", "map_size_column" })
            {
                view.ReplaceParameterValue(paramName, initialNames, element.DisplayNameEl);
            }
            view.ReplaceInParameterValues("echarts_title", "%" + initialLabel + "%", "%" + element.DisplayNameEl + "%");
            view.ReplaceInParameterValues("chartjs_title", "%" + initialLabel + "%", "%" + element.DisplayNameEl + "%");
            view.ReplaceInParameterValues("plotly_title", "%" + initialLabel + "%", "%" + element.DisplayNameEl + "%");
        }

        void drillModel(ReportModel model, string src, string dst, string val, ref string destLabel, ref string srcRestriction, Report newReport, Report rootReport)
        {
            //First remove hidden elements
            model.Elements.RemoveAll(i => i.PivotPosition == PivotPosition.Hidden);

            //Clear max number of records
            model.MaxNumberOfRecords = 0;

            foreach (var element in model.Elements.Where(i => i.MetaColumnGUID == src).ToList())
            {
                var els = new Dictionary<ReportElement, string>();
                if (val != null)
                {
                    //Drill Down, check src
                    ReportRestriction restriction = ReportRestriction.CreateReportRestriction();
                    model.Restrictions.Add(restriction);
                    restriction.Source = model.Source;
                    restriction.Report = newReport;
                    restriction.Model = model;
                    restriction.MetaColumnGUID = src;
                    restriction.Operator = Operator.Equal;
                    restriction.SetDefaults();
                    restriction.IsForNavigation = true;
                    if (val == "") restriction.Operator = Operator.IsEmpty;
                    restriction.SetNavigationValue(val);
                    if (!string.IsNullOrEmpty(model.Restriction)) model.Restriction = string.Format("({0}) {1} ", model.Restriction, model.IsLINQ ? "&&" : "AND");
                    model.Restriction += restriction.Pattern;

                    srcRestriction = restriction.GeNavigationDisplayValue();

                    if (rootReport.ExecutionView.GetBoolValue(Parameter.DrillAllParameter))
                    {
                        //Check if children are involved

                        //Elements having a child reaching the src -> they are now the src 
                        foreach (var child in model.Elements.Where(i => i.MetaColumn.DrillChildren.Contains(src)))
                        {
                            els.Add(child, src);
                        }

                        //Children elements of the new dst, change dst element to its child 
                        var destColumn = model.Source.MetaData.AllColumns.FirstOrDefault(i => i.GUID == dst);
                        if (destColumn != null && destColumn.DrillChildren.Count > 0)
                        {
                            var childColumn = model.Source.MetaData.AllColumns.Where(i => destColumn.DrillChildren.Contains(i.GUID)).OrderBy(i => i.DisplayOrder).FirstOrDefault();
                            if (childColumn != null)
                            {
                                //Set new GUID for chidren
                                foreach (var child in model.Elements.Where(i => i.MetaColumnGUID == dst))
                                {
                                    els.Add(child, childColumn.GUID);
                                }
                            }
                        }
                    }
                }
                else
                {
                    //Drill Up: Remove restrictions
                    var restrictions = model.Restrictions.Where(i => i.MetaColumnGUID == dst).ToList();
                    foreach (var restr in restrictions)
                    {
                        model.Restrictions.Remove(restr);
                        model.Restriction = model.Restriction.Replace(restr.Pattern, model.IsLINQ ? "true" : "1=1");
                    }

                    //Check if parents are involved
                    if (rootReport.ExecutionView.GetBoolValue(Parameter.DrillAllParameter))
                    {
                        //Check element having a child to dest
                        //First metacolumn sorted by DisplayOrder
                        var parentColumn = model.Source.MetaData.AllColumns.Where(i => i.DrillChildren.Contains(dst)).OrderBy(i => i.DisplayOrder).FirstOrDefault();
                        if (parentColumn != null)
                        {
                            //Set new GUID for parents
                            foreach (var parent in model.Elements.Where(i => i.MetaColumnGUID == dst))
                            {
                                els.Add(parent, parentColumn.GUID);
                            }
                        }

                        //Check element having a child to src
                        foreach (var child in element.MetaColumn.DrillChildren)
                        {
                            foreach (var parent in model.Elements.Where(i => i.MetaColumnGUID == child))
                            {
                                els.Add(parent, src);
                            }
                        }
                    }
                }
                //Set new GUIDs
                if (!model.Elements.Exists(i => i.MetaColumnGUID == dst))
                {
                    if (element != null)
                    {
                        changeElementGUID(element, dst, newReport.ExecutionView);
                        destLabel = element.DisplayNameElTranslated;
                    }

                    foreach (var el in els)
                    {
                        changeElementGUID(el.Key, el.Value, newReport.ExecutionView);
                    }
                }
            }
        }
    }
}
