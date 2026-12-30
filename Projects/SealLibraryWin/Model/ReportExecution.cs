//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.Linq;
using Seal.Helpers;
using System.Data;
using System.IO;
using System.Threading;
using RazorEngine.Templating;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using DocumentFormat.OpenXml;

namespace Seal.Model
{
    /// <summary>
    /// Main worker class that handles a report execution and rendering.
    /// </summary>
    public class ReportExecution
    {
        //Actions Keywords...
        /// <summary>
        /// Name of the form parameter containing the action to perform
        /// </summary>
        public const string ActionCommand = "action";

        /// <summary>
        /// Action keyword to execute a report
        /// </summary>
        public const string ActionExecuteReport = "ActionExecuteReport";
        /// <summary>
        /// Action keyword to refresh the execution status of a report
        /// </summary>
        public const string ActionRefreshReport = "ActionRefreshReport";
        /// <summary>
        /// Action keyword to cancel a report execution
        /// </summary>
        public const string ActionCancelReport = "ActionCancelReport";
        /// <summary>
        /// Action keyword to update a view parameter
        /// </summary>
        public const string ActionUpdateViewParameter = "ActionUpdateViewParameter";
        /// <summary>
        /// Action keyword to perform a navigation (drill or sub-report)
        /// </summary>
        public const string ActionNavigate = "ActionNavigate";
        /// <summary>
        /// Action keyword to perform a login
        /// </summary>
        public const string ActionLogin = "ActionLogin";
        /// <summary>
        /// Action keyword to perform a logout
        /// </summary>
        public const string ActionLogout = "ActionLogout";
        /// <summary>
        /// Action keyword to set the user information (culture)
        /// </summary>
        public const string ActionSetUserInfo = "ActionSetUserInfo";
        /// <summary>
        /// Action keyword to get the navigation links of a report
        /// </summary>
        public const string ActionGetNavigationLinks = "ActionGetNavigationLinks";
        /// <summary>
        /// Action keyword to get table data (page table load or server pagination)
        /// </summary>
        public const string ActionGetTableData = "ActionGetTableData";
        /// <summary>
        /// Action keyword to get the values of an enumerated list
        /// </summary>
        public const string ActionGetEnumValues = "ActionGetEnumValues";
        /// <summary>
        /// Action keyword to update the values of an enumerated list (dynamic filter)
        /// </summary>
        public const string ActionUpdateEnumValues = "ActionUpdateEnumValues";
        /// <summary>
        /// Action keyword to execute a report from a trigger (restriction triggering the execution)
        /// </summary>
        public const string ActionExecuteFromTrigger = "ActionExecuteFromTrigger";

        //Html Ids Keywords
        /// <summary>
        /// Html id of the report header form
        /// </summary>
        public const string HtmlId_header_form = "header_form";
        /// <summary>
        /// Html id of the execution progress bar
        /// </summary>
        public const string HtmlId_progress_bar = "progress_bar";
        /// <summary>
        /// Html id of the progress bar dedicated to tasks
        /// </summary>
        public const string HtmlId_progress_bar_tasks = "progress_bar_tasks";
        /// <summary>
        /// Html id of the progress bar dedicated to models
        /// </summary>
        public const string HtmlId_progress_bar_models = "progress_bar_models";
        /// <summary>
        /// Html id of the execution messages container
        /// </summary>
        public const string HtmlId_execution_messages = "execution_messages";
        /// <summary>
        /// Html id of the input containing the navigation id
        /// </summary>
        public const string HtmlId_navigation_id = "navigation_id";
        /// <summary>
        /// Html id of the input containing the navigation parameters
        /// </summary>
        public const string HtmlId_navigation_parameters = "navigation_parameters";
        /// <summary>
        /// Html id of the input containing the execution GUID
        /// </summary>
        public const string HtmlId_execution_guid = "execution_guid";
        /// <summary>
        /// Html id of the navigation menu
        /// </summary>
        public const string HtmlId_navigation_menu = "nav_menu";

        /// <summary>
        /// Current report being executed
        /// </summary>
        public Report Report = null;

        /// <summary>
        /// Root report when navigation has occured
        /// </summary>
        public Report RootReport = null;

        /// <summary>
        /// The parameter used if the execution was for a navigation
        /// </summary>
        public string NavigationParameter = null;

        /// <summary>
        /// Object that can be used at run-time for any purpose
        /// </summary>
        public object Tag;

        /// <summary>
        /// Render the report and returns the result
        /// </summary>
        public string Render()
        {
            //Render report
            Report.LogMessage("Rendering report...");

            string templateErrors = "";
            ReportView masterView = Report.ExecutionView;

            masterView.InitTemplates(masterView, ref templateErrors);
            if (!string.IsNullOrEmpty(templateErrors))
            {
                Report.LogMessage(templateErrors);
                Report.ExecutionErrors += templateErrors;
            }

            string result = masterView.Parse();
            if (!string.IsNullOrEmpty(masterView.Error))
            {
                result += Helper.ToHtml(string.Format("{0}\r\nExecution errors:\r\n{1}\r\nExecution messages:\r\n{2}", masterView.Error, Report.ExecutionErrors, Report.ExecutionMessages));
            }

            return result;
        }

        void checkHTMLPrintResult()
        {
            var generatePrintResult = false;

            //Check if JavaScript charts are involved, if so render the HTML first, so it can be used in the renderers (HTMLResultFilePath)
            if (Report.Format == ReportFormat.PDF &&
                (Report.HasEChartsChart || Report.HasChartJSChart || Report.HasPlotlyChart || Report.HasGauge || Report.HasMap)
                ) generatePrintResult = true;

            //Excel: the HTML is only required if the picture of a Map or a Gauge is inserted (option of the Excel renderer of the view)
            if (Report.Format == ReportFormat.Excel && (Report.HasMapPictureForExcel || Report.HasGaugePictureForExcel)) generatePrintResult = true;

            //PDF conversion requires Print Result
            if (Report.Format == ReportFormat.HTML2PDF) generatePrintResult = true;

            if (generatePrintResult)
            {
                var orignalFormat = Report.Format;
                try
                {
                    //Reserve the name before rendering: the rendering takes time and a concurrent export of the same report must not get the same path
                    string htmlPath = FileHelper.GetUniqueFileName(Path.Combine(Report.GenerationFolder, Path.GetFileNameWithoutExtension(Report.ResultFileName) + ".html"), "", true);

                    //Reset identifiers
                    foreach (var page in Report.Models.SelectMany(i => i.Pages)) page.Identifiers.Clear();

                    Report.Format = ReportFormat.print;
                    Report.OnlyBody = false;
                    Report.Status = ReportStatus.RenderingResult;
                    string html = Render();
                    File.WriteAllText(htmlPath, html.Trim(), Encoding.UTF8);
                    Report.HTMLResultFilePath = htmlPath;
                }
                finally
                {
                    Report.Format = orignalFormat;
                }
            }
        }


        /// <summary>
        /// Returns the content written in the result file: leading and trailing line breaks are removed for a CSV result (spaces are significant), otherwise the result is trimmed
        /// </summary>
        string getResultFileContent(string result)
        {
            return Report.Format == ReportFormat.csv ? result.Trim('\r', '\n') : result.Trim();
        }

        /// <summary>
        /// Render the report result
        /// </summary>
        public void RenderResult()
        {
            Report.Status = ReportStatus.RenderingResult;

            checkHTMLPrintResult();

            string result = Render();
            try
            {
                //Check that the file has not been done by the Renderer
                if (Report.Renderer == null || string.IsNullOrEmpty(File.ReadAllText(Report.ResultFilePath).Trim()))
                {
                    File.WriteAllText(Report.ResultFilePath, getResultFileContent(result), Report.ResultFileEncoding);
                }
            }
            catch (Exception ex)
            {
                //unable to write in the result file -> get one from temp or web publish...
                lock (Repository.PathLock)
                {
                    string newFolder = FileHelper.TempApplicationDirectory;
                    string newPath = FileHelper.GetUniqueFileName(Path.Combine(newFolder, Report.ResultFileName), "." + Report.ResultExtension, true);
                    Report.ExecutionMessages += string.Format("Unable to write to '{0}'.\r\nChanging report result to '{1}'.\r\n{2}\r\n", Report.ResultFilePath, newPath, ex.Message);
                    Report.ResultFilePath = newPath;
                    File.WriteAllText(Report.ResultFilePath, getResultFileContent(result), Report.ResultFileEncoding);
                }
            }
        }

        /// <summary>
        /// Render only the HTML result for display 
        /// </summary>
        public void RenderHTMLDisplay()
        {
            Report.Status = ReportStatus.RenderingDisplay;
            //Case of pure HTML, we render Both as the Display and the Result file are the same
            if (Report.IsBasicHTMLWithNoOutput)
            {
                Report.ResultFilePath = Report.HTMLDisplayFilePath;
            }
            string result = Render();
            Debug.WriteLine(string.Format("RenderHTMLDisplay {0} {1} {2}", Report.HTMLDisplayFilePath, Report.Status, Report.ExecutionGUID));
            File.WriteAllText(Report.HTMLDisplayFilePath, result, Encoding.UTF8);
            if (!Report.Cancel && Report.IsBasicHTMLWithNoOutput) executeTasks(ExecutionStep.AfterRendering);
        }

        /// <summary>
        /// Render the HTML display for the Web Server
        /// </summary>
        public void RenderHTMLDisplayForViewer()
        {
            string result = Render();
            Debug.WriteLine(string.Format("RenderHTMLDisplayForViewer {0} {1} {2}", Report.HTMLDisplayFilePath, Report.Status, Report.ExecutionGUID));

            File.WriteAllText(Report.HTMLDisplayFilePath, result, Encoding.UTF8);
        }

        /// <summary>
        /// Execute the current report
        /// </summary>
        public void Execute()
        {
            Report.ExecutionMessages = Report.InitScriptsExecutionMessages;
            Report.ExecutionErrors = "";
            Report.ExecutionErrorStackTrace = "";
            Report.HasQueryTimeout = false;
            Report.Status = ReportStatus.NotExecuted;
            CurrentEnumValues.Clear();

            Report.InitForExecution();
            if (Report.HasErrors)
            {
                Report.Cancel = true;
                //Audit
                if (Report.ExecutionContext != ReportExecutionContext.TaskScheduler && Report.AuditExecution) Audit.LogReportAudit(Report, null);
                //Log files
                Report.LogExecution();
            }
            else
            {
                if (Report.ForOutput) Report.OutputToExecute.Information = "";
                string userInfo = "No security context";
                if (Report.SecurityContext != null) userInfo = string.Format("User:'{0}' Groups:'{1}'", Report.SecurityContext.Name, Report.SecurityContext.SecurityGroupsDisplay);
                Report.LogMessage("Starting execution of '{0}' ({1})...", Path.GetFileNameWithoutExtension(Report.FilePath), userInfo);
                Report.ExecutionCommonRestrictions = null;
                Report.ExecutionViewRestrictions = null;
                //Force rebuild of the lists and values shared
                _ = Report.ExecutionCommonRestrictions;
                _ = Report.ExecutionViewRestrictions;

                Report.Status = ReportStatus.Executing;
                Report.Cancel = false;
                Report.ExecutionStartDate = DateTime.Now;
                Task.Run(() => ExecuteAsync());

                Thread.Sleep(100);
            }
        }

        private async void ExecuteAsync()
        {
            try
            {
                try
                {
                    foreach (var restriction in Report.AllRestrictions) restriction.ValidationErrors = "";
                    saveInitialRestrictions();
                    if (Report.InputRestrictions.Count > 0 && Report.ExecutionContext != ReportExecutionContext.TaskScheduler && !Report.CheckingExecution && !Report.IsNavigating)
                    {
                        //check input restrictions if report has already been executed
                        CheckInputRestrictions();
                    }

                    //Init taks progression
                    foreach (var task in Report.Tasks) task.Progression = 0;

                    //Tasks before model
                    if (!Report.Cancel) executeTasks(ExecutionStep.BeforeModel);

                    //Build models
                    if (!Report.Cancel)
                    {
                        await buildModelsAsync();
                    }

                    //Tasks before rendering
                    if (!Report.Cancel) executeTasks(ExecutionStep.BeforeRendering);
                }
                catch (Exception ex)
                {
                    Report.TemplateParsingErrors = ex.Message;
                }
                //Render report
                Report.ExecutionRenderingDate = DateTime.Now;
                //Render first to get the result file, necessary if new extension or for output
                if (!Report.Cancel && !Report.IsBasicHTMLWithNoOutput && !Report.DataOnly)
                {
                    bool originalOnlyBody = Report.OnlyBody;
                    try
                    {
                        Report.OnlyBody = false;
                        RenderResult();
                    }
                    finally
                    {
                        Report.OnlyBody = originalOnlyBody;
                    }
                    Report.LogMessage("Report result generated in '{0}'", Report.DisplayResultFilePath);
                    if (!Report.Cancel) executeTasks(ExecutionStep.AfterRendering);
                }

                if (!Report.Cancel && Report.OutputToExecute != null)
                {
                    if (!Report.HasErrors)
                    {
                        //Tasks before output
                        executeTasks(ExecutionStep.BeforeOutput);

                        ProcessOutput();
                    }
                    else
                    {
                        SetError("Report in error. The output is cancelled.");
                        Report.Cancel = true;
                    }
                }

                //Manage the display 
                if (Report.ExecutionContext != ReportExecutionContext.TaskScheduler && !Report.DataOnly)
                {
                    //Generate Display HTML
                    RenderHTMLDisplay();
                }

                //Tasks after execution
                if (!Report.Cancel) executeTasks(ExecutionStep.AfterExecution);

                //Open external result viewer
                if (!Report.HasErrors && !Report.ForOutput && Report.ExecutionContext == ReportExecutionContext.DesignerReport && !Report.CheckingExecution && Report.HasExternalViewer && !Report.SkipExternalViewer)
                {
                    var p = new Process();
                    p.StartInfo = new ProcessStartInfo(Report.ResultFilePath) { UseShellExecute = true };
                    p.Start();
                }
            }
            catch (Exception ex)
            {
                Report.TemplateParsingErrors = ex.Message;
                Helper.WriteLogException("ExecuteAsync", ex);
            }
            finally
            {
                Report.Status = ReportStatus.Executed;
                Debug.WriteLine(string.Format("ExecuteThread {0} {1}", Report.Status, Report.ExecutionGUID));
                Report.ExecutionEndDate = DateTime.Now;

                if (!Report.HasValidationErrors)
                {
                    //Audit
                    if (Report.ExecutionContext != ReportExecutionContext.TaskScheduler && Report.AuditExecution) Audit.LogReportAudit(Report, null);
                    //Log files
                    Report.LogExecution();
                }
            }
        }

        /// <summary>
        /// Add an execution error
        /// </summary>
        public void SetError(string error, params object[] args)
        {
            //strings are supposed to be thread-safe...
            Report.LogMessage(Report.ExecutionContext == ReportExecutionContext.WebReport || Report.ExecutionContext == ReportExecutionContext.WebReport ? "Unexpected Error: Check details on the Server log files" : error, args);
            Report.ExecutionErrors += string.Format("{0} {1}\r\n", DateTime.Now.ToLongTimeString(), string.Format(error, args));
        }

        private static bool validateDateKeyword(Report report, ReportRestriction restriction, string val, string dateMessage)
        {
            string val2 = report.TranslateDateKeywordsToEnglish(val);
            if (!ReportRestriction.HasDateKeyword(val2))
            {
                restriction.ValidationErrors += string.Format("{0}: '{1}'.\r\n{2}\r\n", report.Translate("Invalid date"), val, dateMessage);
                return false;
            }
            return true;
        }

        private static bool validateNumeric(Report report, ReportRestriction restriction, string val)
        {
            foreach (var v in Helper.GetVals(val))
            {
                double d;
                if (!Helper.ValidateNumeric(v, out d))
                {
                    restriction.ValidationErrors += string.Format("{0}: '{1}'\r\n", report.Translate("Invalid numeric value"), v);
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Set restriction values from input 1,2,3,4
        /// </summary>
        public static void SetRestrictions(Report report, ReportRestriction restriction, string val1, string val2, string val3, string val4, bool checkRequired)
        {
            string dateMessage = report.Translate("Use the date format '{0}' or one of the following keywords:", report.CultureInfo.DateTimeFormat.ShortDatePattern) + " " + report.DateKeywordsList;
            restriction.ValidationErrors = "";

            DateTime dt;

            string val = val1;
            if (restriction.IsDateTime)
            {
                if (string.IsNullOrEmpty(val))
                {
                    restriction.Date1 = DateTime.MinValue;
                    restriction.Date1Keyword = "";
                }
                else if (DateTime.TryParse(val, report.CultureInfo, DateTimeStyles.None, out dt))
                {
                    restriction.Date1Keyword = "";
                    restriction.Date1 = dt;
                }
                else if (validateDateKeyword(report, restriction, val, dateMessage)) restriction.Date1Keyword = report.TranslateDateKeywordsToEnglish(val);
            }
            else if (restriction.IsNumeric)
            {
                if (string.IsNullOrEmpty(val) || validateNumeric(report, restriction, val)) restriction.Value1 = val;
            }
            else restriction.Value1 = val;

            //check required flag
            if (checkRequired && restriction.Required && string.IsNullOrEmpty(val))
            {
                restriction.ValidationErrors += string.Format("{0} '{1}'\r\n", report.Translate("A value is required for"), restriction.DisplayNameElTranslated);
            }

            if (restriction.Prompt != PromptType.PromptOneValue)
            {
                val = val2;
                //check required flag
                if (restriction.Prompt == PromptType.PromptTwoValues && checkRequired && restriction.Required && string.IsNullOrEmpty(val))
                {
                    restriction.ValidationErrors += string.Format("{0} '{1}'\r\n", report.Translate("A value is required for"), restriction.DisplayNameElTranslated);
                }

                if (restriction.IsDateTime)
                {
                    if (string.IsNullOrEmpty(val))
                    {
                        restriction.Date2 = DateTime.MinValue;
                        restriction.Date2Keyword = "";
                    }
                    else if (DateTime.TryParse(val, report.CultureInfo, DateTimeStyles.None, out dt))
                    {
                        restriction.Date2Keyword = "";
                        restriction.Date2 = dt;
                    }
                    else if (validateDateKeyword(report, restriction, val, dateMessage)) restriction.Date2Keyword = report.TranslateDateKeywordsToEnglish(val);
                }
                else if (restriction.IsNumeric)
                {
                    if (string.IsNullOrEmpty(val) || validateNumeric(report, restriction, val)) restriction.Value2 = val;
                }
                else restriction.Value2 = val;

                if (restriction.Prompt != PromptType.PromptTwoValues)
                {
                    val = val3;
                    if (restriction.IsDateTime)
                    {
                        if (string.IsNullOrEmpty(val))
                        {
                            restriction.Date3 = DateTime.MinValue;
                            restriction.Date3Keyword = "";
                        }
                        else if (DateTime.TryParse(val, report.CultureInfo, DateTimeStyles.None, out dt))
                        {
                            restriction.Date3Keyword = "";
                            restriction.Date3 = dt;
                        }
                        else if (validateDateKeyword(report, restriction, val, dateMessage)) restriction.Date3Keyword = report.TranslateDateKeywordsToEnglish(val);
                    }
                    else if (restriction.IsNumeric)
                    {
                        if (string.IsNullOrEmpty(val) || validateNumeric(report, restriction, val)) restriction.Value3 = val;
                    }
                    else restriction.Value3 = val;

                    val = val4;
                    if (restriction.IsDateTime)
                    {
                        if (string.IsNullOrEmpty(val))
                        {
                            restriction.Date4 = DateTime.MinValue;
                            restriction.Date4Keyword = "";
                        }
                        else if (DateTime.TryParse(val, report.CultureInfo, DateTimeStyles.None, out dt))
                        {
                            restriction.Date4Keyword = "";
                            restriction.Date4 = dt;
                        }
                        else if (validateDateKeyword(report, restriction, val, dateMessage)) restriction.Date4Keyword = report.TranslateDateKeywordsToEnglish(val);
                    }
                    else if (restriction.IsNumeric)
                    {
                        if (string.IsNullOrEmpty(val) || validateNumeric(report, restriction, val)) restriction.Value4 = val;
                    }
                    else restriction.Value4 = val;
                }
            }
        }


        void setRestriction(ReportRestriction restriction)
        {
            string op = Report.GetInputRestriction(restriction.OperatorHtmlId);
            var invalidOperator = false;
            if (!string.IsNullOrEmpty(op) && (restriction.OperatorStyle == RestrictionOperatorStyle.Visible || restriction.OperatorStyle == RestrictionOperatorStyle.VisibleWithNulls))
            {
                //Change operator only if allowed and not value only: the value posted may be different from the choices of the list
                if (op != Operator.ValueOnly.ToString() && restriction.Operator != Operator.ValueOnly && op != restriction.Operator.ToString())
                {
                    if (Enum.TryParse(op, out Operator newOperator) && restriction.AllowedDisplayOperators.Contains(newOperator)) restriction.Operator = newOperator;
                    else invalidOperator = true;
                }
            }

            //change values only if operator is specified
            if (!string.IsNullOrEmpty(op))
            {
                if (restriction.IsEnum)
                {
                    List<string> selected_enum = new List<string>();
                    foreach (var enumVal in restriction.MetaEnumValuesRE)
                    {
                        var val = Report.GetInputRestriction(restriction.OptionHtmlId + enumVal.HtmlId);
                        if (val.ToLower() == "true")
                        {
                            selected_enum.Add(enumVal.Id);
                            //Only one restriction
                            if (restriction.Prompt == PromptType.PromptOneValue) break;
                            //Only 2 restrictions
                            if (restriction.Prompt == PromptType.PromptTwoValues && selected_enum.Count == 2) break;
                        }
                    }
                    if (selected_enum.Count > 0)
                        restriction.EnumValues = selected_enum;
                    else
                        restriction.EnumValues.Clear();

                    //check required flag
                    if (restriction.EnumValues.Count == 0 && restriction.Required)
                    {
                        restriction.ValidationErrors += string.Format("{0} '{1}'\r\n", Report.Translate("A value is required for"), restriction.DisplayNameElTranslated);
                    }
                }
                else
                {
                    SetRestrictions(Report, restriction,
                           Report.GetInputRestriction(restriction.ValueHtmlId + "_1"),
                           Report.GetInputRestriction(restriction.ValueHtmlId + "_2"),
                           Report.GetInputRestriction(restriction.ValueHtmlId + "_3"),
                           Report.GetInputRestriction(restriction.ValueHtmlId + "_4"),
                           true
                           );
                }
            }

            //After the values: SetRestrictions() resets the errors
            if (invalidOperator) restriction.ValidationErrors += string.Format("{0} '{1}'\r\n", Report.Translate("Invalid operator for"), restriction.DisplayNameElTranslated);

            //Disable Allow API to avoid reset of the values...
            if (restriction.Prompt == PromptType.None && restriction.AllowAPI) restriction.AllowAPI = false;
        }

        /// <summary>
        /// Values of the prompted restrictions saved before the first user input
        /// </summary>
        Dictionary<ReportRestriction, RestrictionValues> _initialRestrictions = null;

        /// <summary>
        /// Save the initial values of the prompted restrictions (only once, before the first user input)
        /// </summary>
        void saveInitialRestrictions()
        {
            if (_initialRestrictions != null) return;
            _initialRestrictions = new Dictionary<ReportRestriction, RestrictionValues>();
            foreach (var restriction in Report.AllRestrictions.Where(i => i.Prompt != PromptType.None || i.AllowAPI).Distinct())
            {
                _initialRestrictions[restriction] = RestrictionValues.FromRestriction(restriction);
            }
        }

        /// <summary>
        /// Reset the prompted restrictions of the report to their initial values (without executing the report) and return the HTML of the restrictions panel
        /// </summary>
        public string ResetPromptedRestrictions()
        {
            if (Report.IsExecuting) throw new Exception("The report is being executed");

            if (_initialRestrictions != null)
            {
                //Only the restrictions of the main panel, restrictions of Restriction Views are not re-rendered
                var htmlIds = Report.ExecutionPromptedRestrictions.Select(i => i.OperatorHtmlId).ToList();
                foreach (var item in _initialRestrictions.Where(i => htmlIds.Contains(i.Key.OperatorHtmlId)))
                {
                    item.Value.ApplyTo(item.Key, false);
                }
            }

            foreach (var restriction in Report.ExecutionPromptedRestrictions) restriction.ValidationErrors = "";
            CurrentEnumValues.Clear();

            return RenderRestrictionsPanel();
        }

        /// <summary>
        /// Return the HTML of the restrictions panel with the current values and validation errors of the prompted restrictions
        /// </summary>
        public string RenderRestrictionsPanel()
        {
            //Render the restrictions panel (GenerateHTMLDisplay requires the RenderingDisplay status)
            var status = Report.Status;
            try
            {
                Report.Status = ReportStatus.RenderingDisplay;
                var view = Report.ExecutionView;
                var key = view.GetPartialTemplateKey("Report.iRestrictions", view);
                return RazorHelper.CompileExecute(view.Template.GetPartialTemplateText("Report.iRestrictions"), view, key);
            }
            finally
            {
                Report.Status = status;
            }
        }

        /// <summary>
        /// Check the current input restriction values
        /// </summary>
        public void CheckInputRestrictions()
        {
            try
            {
                //A restriction shared by several models (e.g. taken from a reference model) is checked once: its validation errors are not repeated
                var done = new HashSet<ReportRestriction>();
                foreach (ReportRestriction restriction in Report.ExecutionInputValues.Where(i => i.Prompt != PromptType.None || i.AllowAPI))
                {
                    if (done.Add(restriction)) setRestriction(restriction);
                }

                foreach (ReportModel model in Report.Models)
                {
                    foreach (ReportRestriction restriction in model.AllExecutionRestrictions.Where(i => i.Prompt != PromptType.None || i.AllowAPI))
                    {
                        if (done.Add(restriction)) setRestriction(restriction);
                    }

                    if (model.IsLINQ)
                    {
                        foreach (ReportModel subModel in model.LINQSubModels)
                        {
                            foreach (ReportRestriction restriction in subModel.AllExecutionRestrictions.Where(i => i.Prompt != PromptType.None || i.AllowAPI))
                            {
                                if (done.Add(restriction)) setRestriction(restriction);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Report.ExecutionErrors += ex.Message;
            }
        }

        /// <summary>
        /// List of models being executed
        /// </summary>
        Dictionary<string, ReportModel> _runningModels = new Dictionary<string, ReportModel>();

        /// <summary>
        /// List of No SQL subtables being executed
        /// </summary>
        Dictionary<string, MetaTable> _runningSubTables = new Dictionary<string, MetaTable>();

        /// <summary>
        /// List of models to execute after cleaning of models involved in View Restrictions
        /// </summary>
        public List<ReportModel> GetReportModelsToExecute()
        {
            var result = new List<ReportModel>();

            //No execution if validation error
            if (Report.HasValidationErrors)
            {
                return result;
            }

            if ((RootReport != null && RootReport.IsNavigating) || Report.ExecutionTriggerView != null)
            {
                //Navigation or trigger view, we execute all the models
                result = Report.ExecutionModels;
            }
            else
            {
                //Check if an input value is prompted for a Restriction View
                if (Report.InputValues.Exists(i => i.Prompt != PromptType.None && Report.ExecutionViewRestrictions.Contains(i)))
                {
                    //If yes, add only models with the Force Execution flag
                    foreach (ReportModel model in Report.ExecutionModels)
                    {
                        if (Report.AllViews.Exists(j => j.Model == model && j.GetBoolValue(Parameter.ForceExecutionParameter)))
                        {
                            result.Add(model);
                        }
                    }
                }
                else
                {
                    //If not, add all models, except those having a restriction in a Restriction View (unless force_execution flag is set)
                    foreach (ReportModel model in Report.ExecutionModels)
                    {
                        //Skip models having view restriction not triggered
                        if (model.AllExecutionRestrictions.Exists(i => Report.IsInRestrictionView(i)))
                        {
                            if (Report.ExecutionTriggerView == null || !model.AllExecutionRestrictions.Exists(i => Report.ExecutionTriggerView.Restrictions.Contains(i)))
                            {
                                //The model was not triggered, skip it if the model has not a view with force_execution flag to true
                                if (!Report.AllViews.Exists(j => j.Model == model && j.GetBoolValue(Parameter.ForceExecutionParameter)))
                                {
                                    model.Pages.Clear();
                                    model.ResultTable = null;
                                    continue;
                                }
                            }
                        }
                        result.Add(model);
                    }
                }
            }
            return result;
        }

        async Task buildModelsAsync()
        {
            Report.LogMessage("Starting to build models...");

            _runningModels.Clear();
            _runningSubTables.Clear();
            var models = GetReportModelsToExecute();
            //Build SQL and Fill Result table
            var tasks = new List<Task>();
            var sets = (from model in models orderby model.ExecutionSet select model.ExecutionSet).Distinct();
            foreach (var set in sets)
            {
                Report.LogMessage("Build models of Execution set {0}...", set);
                var setModels = models.Where(i => i.ExecutionSet == set).ToList();
                if (MaxParallelModels > 1 && setModels.Count > 1)
                {
                    await buildResultTablesParallel(setModels, tasks);
                }
                else
                {
                    foreach (ReportModel model in setModels)
                    {
                        tasks.Add(buildResultTables(model));
                    }
                }

                await Task.WhenAll(tasks);
            }
            Report.RenderOnly = false;
            _runningModels.Clear();
            _runningSubTables.Clear();

            //Cancel execution
            if (Report.Cancel)
            {
                if (tasks.Exists(i => i.Status == TaskStatus.Running))
                {
                    Report.LogMessage("Warning: At least a Model Task is still running !\r\n");
                }

                foreach (ReportModel model in Report.Models)
                {
                    model.CancelCommand();
                }
            }
        }

        private async Task buildResultTables(ReportModel model)
        {
            await LoadResultTableModel(model);
            BuildResultPagesModel(model);
        }

        /// <summary>
        /// If set, replaces the 'Maximum parallel models' of the report (e.g. for the tests)
        /// </summary>
        public static int? MaxParallelModelsOverride = null;

        /// <summary>
        /// Maximum number of SQL queries of models executed at the same time by a report execution (models of the same Execution set), from 1 to 16: MaxParallelModelsOverride if set, otherwise the 'Maximum parallel models' of the report (4 by default).
        /// </summary>
        public int MaxParallelModels
        {
            get
            {
                var value = MaxParallelModelsOverride ?? Report?.MaxParallelModels ?? 4;
                return Math.Clamp(value, 1, 16);
            }
        }

        /// <summary>
        /// Builds the models of an Execution set: the queries of the SQL models are executed in parallel (MaxParallelModels at most).
        /// The models share elements and restrictions (reference model), so the SQL is built one model after the other, and the results (enumerated lists, load scripts, pages) are completed one model after the other, in the order of the models.
        /// </summary>
        private async Task buildResultTablesParallel(List<ReportModel> setModels, List<Task> tasks)
        {
            var semaphore = new SemaphoreSlim(MaxParallelModels);
            var fetches = new Dictionary<ReportModel, Task>();
            var prepared = new HashSet<ReportModel>();
            var sqls = new HashSet<string>();
            foreach (var model in setModels)
            {
                if (Report.Cancel) break;
                if (model.ExecResultTableLoaded || (model.ResultTable != null && Report.RenderOnly)) continue; //Done by LoadResultTableModel()
                try
                {
                    Report.LogMessage("Model '{0}': Loading result table...", model.Name);
                    model.PrepareResultTable();
                    prepared.Add(model);
                    //A model having the same SQL as a previous model may get its result table from it (ShareResultTable): it is filled after it
                    if (model.IsSQLFill && sqls.Add(model.Sql))
                    {
                        var fetch = Task.Run(async () =>
                        {
                            var wait = System.Diagnostics.Stopwatch.StartNew();
                            await semaphore.WaitAsync();
                            if (ReportModel.SlowStepSeconds > 0 && wait.Elapsed.TotalSeconds >= ReportModel.SlowStepSeconds)
                                Report.LogMessage("Model '{0}': Waiting for the other models (at most {1} queries at the same time): {2} s.", model.Name, MaxParallelModels, wait.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                            try
                            {
                                if (!Report.Cancel) model.FetchResultTable(_runningModels);
                            }
                            finally
                            {
                                semaphore.Release();
                            }
                        });
                        fetches.Add(model, fetch);
                        tasks.Add(fetch);
                    }
                }
                catch (Exception ex)
                {
                    if (string.IsNullOrEmpty(model.ExecutionError)) model.ExecutionError = ex.Message;
                    SetError("Error in model '{0}': {1}", model.Name, ex.Message);
                }
            }

            //Complete the models in their order
            foreach (var model in setModels)
            {
                if (prepared.Contains(model))
                {
                    try
                    {
                        //The SQL of the next models was built meanwhile: elements and restrictions shared through a reference model are set again for this model
                        model.RestoreElementsState();
                        if (fetches.TryGetValue(model, out var fetch))
                        {
                            await fetch;
                            if (!Report.Cancel) model.CompleteResultTable();
                        }
                        else
                        {
                            await model.FillPreparedResultTableAsync(_runningModels, _runningSubTables);
                        }
                        if (!string.IsNullOrEmpty(model.ExecutionError)) throw new Exception(model.ExecutionError);
                        if (!Report.Cancel) model.ExecResultTableLoaded = true;
                    }
                    catch (Exception ex)
                    {
                        if (string.IsNullOrEmpty(model.ExecutionError)) model.ExecutionError = ex.Message;
                        SetError("Error in model '{0}': {1}", model.Name, ex.Message);
                    }
                }
                else if (string.IsNullOrEmpty(model.ExecutionError))
                {
                    await LoadResultTableModel(model);
                }
                BuildResultPagesModel(model);
            }
        }

        /// <summary>
        /// Load the result table of a report model
        /// </summary>
        public async Task LoadResultTableModel(ReportModel model)
        {
            try
            {
                if (!model.ExecResultTableLoaded)
                {
                    //Handle render only
                    if (model.ResultTable == null || !Report.RenderOnly)
                    {
                        Report.LogMessage("Model '{0}': Loading result table...", model.Name);

                        await model.FillResultTableAsync(_runningModels, _runningSubTables);

                        if (!string.IsNullOrEmpty(model.ExecutionError)) throw new Exception(model.ExecutionError);
                    }
                    else
                    {
                        Report.LogMessage("Model '{0}': Rendering only, using previous result table.", model.Name);
                    }

                    model.ExecResultTableLoaded = true;
                }
            }
            catch (Exception ex)
            {
                if (string.IsNullOrEmpty(model.ExecutionError)) model.ExecutionError = ex.Message;
                SetError("Error in model '{0}': {1}", model.Name, ex.Message);
            }
        }

        private void AddEnumRows(ReportModel model, ReportElement element, List<string> enumValues, DataRow row, ref int index, List<ResultCell[]> dimensions)
        {
            ReportElement[] elements = model.Elements.Where(i => i.PivotPosition != PivotPosition.Data && i.PivotPosition != PivotPosition.Hidden && i != element).ToArray();
            var dimension = GetResultCells(elements, row);
            int initialCount = dimensions.Count;
            FindDimension(dimension, dimensions);
            if (initialCount == dimensions.Count) return; //The dimension has been done already

            //Force enum value by adding a new row per value to add...
            foreach (var enumValue in enumValues)
            {
                var newRow = model.ResultTable.NewRow();
                for (int i = 0; i < model.ResultTable.Columns.Count; i++)
                {
                    object obj = row[i];
                    var colName = model.ResultTable.Columns[i].ColumnName;
                    if (element.SQLColumnName == colName) obj = enumValue;
                    else if (model.Elements.Exists(j => j.PivotPosition == PivotPosition.Data && j.SQLColumnName == colName)) obj = DBNull.Value; //Null value for data
                    newRow[i] = obj;
                }
                model.ResultTable.Rows.InsertAt(newRow, index++);
            }
        }

        /// <summary>
        /// Build the result pages of a report model
        /// </summary>
        public void BuildResultPagesModel(ReportModel model)
        {
            try
            {
                if (!Report.Cancel && model.ResultTable == null && string.IsNullOrEmpty(model.ExecutionError)) throw new Exception("The Result Table of the model was not loaded. Call LoadResultTableModel() first...");
                //if (model.ResultTable == null) return;

                model.SetColumnsName();

                //Force enum values
                if (model.ResultTable != null && model.Elements.Exists(i => i.IsEnum && i.ShowAllEnums))
                {
                    var enumsValues = new Dictionary<ReportElement, List<string>>();
                    //Build list of enum values to force
                    foreach (var element in model.Elements.Where(i => i.IsEnum && i.ShowAllEnums))
                    {
                        var values = new List<string>();
                        foreach (var val in element.EnumEL.GetValues(model.Connection)) values.Add(element.Model.EnumDisplayValue(element.EnumEL, val.Id));
                        enumsValues.Add(element, values);
                    }

                    //First remove all used values
                    foreach (DataRow row in model.ResultTable.Rows)
                    {
                        if (Report.Cancel) break;

                        ReportElement[] elements = model.Elements.Where(i => i.PivotPosition != PivotPosition.Data && i.IsEnum && i.ShowAllEnums).ToArray();
                        foreach (var enumValueCell in GetResultCells(elements, row))
                        {
                            enumsValues[enumValueCell.Element].Remove(enumValueCell.DisplayValue);
                        }
                    }

                    foreach (var enumEl in enumsValues)
                    {
                        int index = 0;
                        var dimensions = new List<ResultCell[]>();
                        while (index < model.ResultTable.Rows.Count)
                        {
                            AddEnumRows(model, enumEl.Key, enumEl.Value, model.ResultTable.Rows[index], ref index, dimensions);
                            index++;
                        }
                    }

                    //Resort...
                    model.ResultTable.DefaultView.Sort = model.execOrderByNameClause.ToString();
                    model.ResultTable = model.ResultTable.DefaultView.ToTable();
                }

                if (model.ResultTable != null)
                {
                    //Handle set Zero to Null in the result table
                    foreach (var element in model.Elements.Where(i => i.PivotPosition == PivotPosition.Data && i.SetNullToZero))
                    {
                        foreach (DataRow row in model.ResultTable.Rows)
                        {
                            if (Report.Cancel) break;
                            if (row[element.SQLColumnName] == DBNull.Value || row[element.SQLColumnName] == null) row[element.SQLColumnName] = 0;
                        }
                    }
                }

                if (!model.ExecResultPagesBuilt)
                {
                    if (!Report.Cancel)
                    {
                        Report.LogMessage("Model '{0}': Building pages...", model.Name);
                        var sortWarning = model.SortWarning;
                        if (sortWarning != null) Report.LogMessage("WARNING for Model '{0}': {1}", model.Name, sortWarning);
                        buildPages(model);
                    }
                    model.Progression = 75; //75% 
                    if (!Report.Cancel)
                    {
                        Report.LogMessage("Model '{0}': Building tables...", model.Name);
                        buildTables(model);
                    }
                    model.Progression = 80; //80% 
                    if (!Report.Cancel)
                    {
                        Report.LogMessage("Model '{0}': Building totals...", model.Name);
                        buildTotals(model);
                    }
                    model.Progression = 85; //85% 
                    //Scripts
                    if (!Report.Cancel && model.HasCellScript) handleCellScript(model);
                    //Series 
                    if (!Report.Cancel && model.HasSerie) buildSeries(model);
                    //Final sort
                    if (!Report.Cancel) finalSort(model);
                    //Sub-totals
                    if (!Report.Cancel) buildSubTotals(model);
                    //Empty repeated
                    if (!Report.Cancel) handleEmptyRepeated(model);
                    //Final script
                    if (!Report.Cancel) handleFinalScript(model);
                    model.Progression = 100; //100% 
                    model.ExecResultPagesBuilt = true;
                }
            }
            catch (Exception ex)
            {
                if (string.IsNullOrEmpty(model.ExecutionError)) model.ExecutionError = ex.Message;
                SetError("Error in model '{0}': {1}", model.Name, ex.Message);
            }
        }

        void executeTasks(ExecutionStep step)
        {
            var tasks = Report.ExecutionTasks.Where(i => i.Step == step).OrderBy(i => i.SortOrder).ToList();
            if (tasks.Count > 0)
            {
                Report.LogMessage("Executing report tasks for step '{0}'...", Helper.GetEnumDescription(typeof(ExecutionStep), step));
            }

            //Temp list to avoid dynamic changes during the task
            foreach (var task in tasks)
            {
                try
                {
                    if (!task.Enabled) continue;

                    if (Report.TaskToExecute != null && task != Report.TaskToExecute) continue; //Exec only one task
                    task.Execution = this;


                    var threadTask = Task.Run(() => TaskExecuteAsync(task));

                    while (!Report.Cancel)
                    {
                        if (threadTask.IsCompleted) break;
                        Thread.Sleep(20);
                    }
                    //Cancel execution
                    if (Report.Cancel)
                    {
                        task.Cancel();
                        int cnt = 10; //Wait up to 5 seconds
                        while (--cnt >= 0 && !threadTask.IsCompleted) Thread.Sleep(500);
                    }

                    if (threadTask.Status == TaskStatus.Running)
                    {
                        Report.LogMessage("Warning: Task '{0}' is still running !\r\n", task.Name);
                    }

                    if (!string.IsNullOrEmpty(task.DbInfoMessage.ToString()))
                    {
                        Report.LogMessage("Database information message:\r\n{0}", task.DbInfoMessage.ToString().Trim());
                    }
                }
                catch (Exception ex)
                {
                    if (task.IgnoreError)
                    {
                        Report.LogMessage("Error ignored: Got unexpected error when executing task '{0}'\r\n{1}\r\n", task.Name, ex.Message);
                    }
                    else
                    {
                        throw;
                    }
                }

                if (Report.Cancel) break;
            }
        }

        private void TaskExecuteAsync(ReportTask task)
        {
            try
            {
                task.Execute();
            }
            catch (Exception ex)
            {
                task.HandleException(ex);
            }
        }

        private void setSubReportNavigation(ResultCell[] cellsToAssign, ResultCell[] cellValues)
        {
            for (int i = 0; i < cellsToAssign.Length && _processSubReports; i++)
            {
                if (cellsToAssign[i] != null && cellsToAssign[i].Element != null && cellsToAssign[i].Element.MetaColumn != null)
                {
                    foreach (var subreport in cellsToAssign[i].Element.MetaColumn.SubReports)
                    {
                        foreach (var guid in subreport.Restrictions)
                        {
                            bool done = false;
                            for (int j = 0; j < cellValues.Length && !done; j++)
                            {
                                if (guid == cellValues[j].Element.MetaColumnGUID)
                                {
                                    cellsToAssign[i].SubReportValues.Add(cellValues[j]);
                                    done = true;
                                }
                            }
                            //try in the cells themselves...
                            for (int j = 0; j < cellsToAssign.Length && !done; j++)
                            {
                                if (guid == cellsToAssign[j].Element.MetaColumnGUID)
                                {
                                    cellsToAssign[i].SubReportValues.Add(cellsToAssign[j]);
                                    done = true;
                                }
                            }
                        }
                    }
                }
            }
        }

        bool _processSubReports = false;
        private void buildPages(ReportModel model)
        {
            _processSubReports = model.Elements.Exists(i => i.MetaColumn.SubReports.Count > 0);

            model.Pages.Clear();
            if (model.ResultTable == null) return;

            ResultCell[] currentPageValues = null;
            ResultPage currentPage = null;

            //Build pages
            foreach (DataRow row in model.ResultTable.Rows)
            {
                if (Report.Cancel) break;

                ResultCell[] pageValues = GetResultCells(PivotPosition.Page, row, model);
                ResultCell[] rowValues = GetResultCells(PivotPosition.Row, row, model);
                ResultCell[] columnValues = GetResultCells(PivotPosition.Column, row, model);
                ResultCell[] dataValues = GetResultCells(PivotPosition.Data, row, model);
                ResultCell[] hiddenValues = GetResultCells(PivotPosition.Hidden, row, model);

                bool createPage = false;
                if (currentPageValues == null)
                {
                    createPage = true;
                }
                else
                {
                    createPage = IsDifferent(currentPageValues, pageValues);
                }
                currentPageValues = pageValues;

                if (createPage)
                {
                    //Build new page
                    currentPage = new ResultPage() { Report = Report, Model = model };
                    //Create Page table
                    currentPage.Pages = pageValues;
                    model.Pages.Add(currentPage);

                    //Set navigation values if any
                    setSubReportNavigation(pageValues, hiddenValues);
                }

                //Set values in page
                if (rowValues.Length > 0)
                {
                    int rowIndex = 0;
                    if (columnValues.Length == 0)
                    {
                        currentPage.Rows.Add(rowValues);
                        rowIndex = currentPage.Rows.Count - 1;
                    }
                    else
                    {
                        //At least a column, we have to find the current row
                        rowIndex = FindDimension(rowValues, currentPage.Rows);
                    }
                    rowValues = currentPage.Rows[rowIndex];
                    //Set navigation values if any
                    setSubReportNavigation(rowValues, hiddenValues);
                }

                int columnIndex = 0;
                if (columnValues.Length > 0)
                {
                    columnIndex = FindDimension(columnValues, currentPage.Columns);
                    columnValues = currentPage.Columns[columnIndex];
                    //Set navigation values if any
                    setSubReportNavigation(columnValues, hiddenValues);
                }

                if (dataValues.Length > 0)
                {
                    ResultData data = new ResultData() { Row = rowValues, Column = columnValues, Data = dataValues, Hidden = hiddenValues };
                    if (!currentPage.Datas.ContainsKey(rowValues))
                    {
                        currentPage.Datas.Add(rowValues, new List<ResultData>());
                    }
                    currentPage.Datas[rowValues].Add(data);
                }
            }

            if (model.Pages.Count == 0)
            {
                model.Pages.Add(new ResultPage() { Report = Report, Model = model });
            }
        }

        private void buildTables(ReportModel model)
        {
            bool hasNullToZero = model.Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.SetNullToZero);

            initialSort(model);

            ResultCell[] headerPageValues = GetHeaderCells(PivotPosition.Page, model);
            ResultCell[] headerRowValues = GetHeaderCells(PivotPosition.Row, model);
            ResultCell[] headerColumnValues = GetHeaderCells(PivotPosition.Column, model);
            ResultCell[] headerDataValues = GetHeaderCells(PivotPosition.Data, model);

            if (headerDataValues.Length == 0 && headerRowValues.Length > 0 && headerColumnValues.Length > 0) Report.LogMessage("WARNING for Model '{0}': Row and Column elements are set but no Data element is specified. Please add a Data element in your model.", model.Name);

            //Summary table headers
            model.SummaryTable = new ResultTable();
            if (model.Pages.Count > 1)
            {
                model.SummaryTable.Lines.Add(headerPageValues);
                model.SummaryTable.BodyStartColumn = 0;
                model.SummaryTable.BodyStartRow = 1;
            }
            foreach (ResultPage page in model.Pages)
            {
                if (Report.Cancel) break;
                //If we have rows and columns OR if there are cell scripts, we have to resort the rows and columns as the SQL cannot do that directly...
                if ((page.Rows.Count > 0 && page.Columns.Count > 0) || model.Elements.Count(e => !string.IsNullOrEmpty(e.CellScript) && e.IsSorted) > 0)
                {
                    if (ResultCell.ShouldSort(page.Rows)) page.Rows.Sort(ResultCell.CompareCells);
                    if (ResultCell.ShouldSort(page.Columns)) page.Columns.Sort(ResultCell.CompareCells);
                }

                //Summary table values
                if (model.Pages.Count > 1) model.SummaryTable.Lines.Add(page.Pages);
                //Page table
                if (page.Rows.Count > 0)
                {
                    page.PageTable = new ResultTable();
                    page.PageTable.Lines.Add(headerPageValues);
                    page.PageTable.Lines.Add(page.Pages);
                }

                //Data table
                page.DataTable = new ResultTable();

                //Calculate line width
                int width = headerRowValues.Length + Math.Max(headerColumnValues.Length, headerDataValues.Length * Math.Max(1, page.Columns.Count));
                ResultCell[] line;

                //First line, only if column values
                if (headerColumnValues.Length > 0 && model.ShowFirstLine)
                {
                    line = new ResultCell[width];
                    if (headerDataValues.Length == 1)
                    {
                        line[0] = headerDataValues[0]; //Case 1 Data, title in first cell
                        if (string.IsNullOrEmpty(line[0].FinalCssClass) && string.IsNullOrEmpty(line[0].FinalCssStyle))
                        {
                            line[0].FinalCssClass = "text-left"; //Force left
                            line[0].FinalCssStyle = "text-align:left;";
                        }
                    }
                    for (int i = 0; i < headerColumnValues.Length; i++) line[headerRowValues.Length + i] = headerColumnValues[i];
                    //case cols, no rows, one data, add data title
                    if (headerColumnValues.Length > 0 && headerRowValues.Length == 0 && headerDataValues.Length == 1 && headerColumnValues.Length < width) line[headerColumnValues.Length] = headerDataValues[0];

                    //Fill empty cells
                    for (int i = 0; i < width; i++) if (line[i] == null) line[i] = new ResultCell() { IsTitle = true };

                    page.DataTable.Lines.Add(line);
                }

                //Intermediate lines, set columns values
                for (int i = 0; i < headerColumnValues.Length + 1; i++)
                {
                    line = new ResultCell[width];
                    if (i < headerColumnValues.Length)
                    {
                        //column values
                        for (int j = 0; j < page.Columns.Count; j++)
                        {
                            int index = headerRowValues.Length + headerDataValues.Length * j;
                            line[index] = page.Columns[j][i];
                            if (headerDataValues.Length > 0 && string.IsNullOrEmpty(line[index].FinalCssClass) && string.IsNullOrEmpty(line[index].FinalCssStyle))
                            {
                                line[index].FinalCssClass = "text-right"; //Force right as the column displays an aggregate
                            }
                        }
                    }
                    else
                    {
                        //headers for rows
                        for (int j = 0; j < headerRowValues.Length; j++) line[j] = headerRowValues[j];
                        //headers for data
                        for (int j = 0; j < Math.Max(1, page.Columns.Count); j++)
                        {
                            int index = headerDataValues.Length * j;
                            foreach (var header in headerDataValues) line[headerRowValues.Length + index++] = header;
                        }
                    }

                    if (headerColumnValues.Length > 0 && headerDataValues.Length <= 1 && i == headerColumnValues.Length - 1)
                    {
                        //Case 1 Data with at least 1 column, or no data with 1 row and a column, one line less as the titles is already set in first cell
                        //headers for rows
                        for (int j = 0; j < headerRowValues.Length; j++) line[j] = headerRowValues[j];
                        i++;
                    }

                    //Fill empty cells
                    for (int j = 0; j < width; j++) if (line[j] == null) line[j] = new ResultCell() { IsTitle = (j < headerRowValues.Length) };

                    page.DataTable.Lines.Add(line);
                }

                //Set start row and column
                page.DataTable.BodyStartRow = page.DataTable.Lines.Count;
                page.DataTable.BodyStartColumn = headerRowValues.Length;

                //Finally row and data values
                if (page.Rows.Count == 0 && page.Datas.Count > 0)
                {
                    //Case no column, force one row to display data
                    page.Rows.Add(new ResultCell[0]);
                }

                foreach (var row in page.Rows)
                {
                    if (Report.Cancel) break;
                    line = new ResultCell[width];
                    //Row values
                    for (int i = 0; i < row.Length && i < width; i++) line[i] = row[i];

                    //Data values
                    List<ResultData> datas = null;
                    if (row.Length == 0 && page.Datas.Count > 0)
                    {
                        //Case no rows
                        datas = new List<ResultData>();
                        foreach (var data0 in page.Datas) datas.AddRange(data0.Value);
                    }
                    //normal case
                    else if (page.Datas.ContainsKey(row)) datas = page.Datas[row];

                    if (datas != null)
                    {
                        foreach (var data in datas)
                        {
                            //find the index of the column values
                            int columnIndex = 0;
                            if (data.Column.Length > 0) columnIndex = FindDimension(data.Column, page.Columns);

                            for (int i = 0; i < data.Data.Length; i++) line[headerRowValues.Length + headerDataValues.Length * columnIndex + i] = data.Data[i];
                        }
                    }
                    page.DataTable.Lines.Add(line);

                    for (int i = 0; i < width; i++) if (line[i] == null) line[i] = new ResultCell() { };
                }

                //Handle set Zero to Null
                if (hasNullToZero)
                {
                    for (int col = page.DataTable.BodyStartColumn; col < page.DataTable.ColumnCount; col++)
                    {
                        for (int row = 0; row < page.DataTable.RowCount; row++)
                        {
                            var cell = page.DataTable[row, col];
                            if (cell != null && !cell.IsTotal && cell.Element != null && cell.Element.PivotPosition == PivotPosition.Data && cell.Element.SetNullToZero)
                            {
                                for (int row2 = page.DataTable.BodyStartRow; row2 < page.DataTable.RowCount; row2++)
                                {
                                    var cell2 = page.DataTable[row2, col];
                                    if (cell2.Element == null && cell2.Value == null)
                                    {
                                        cell2.Element = cell.Element;
                                        cell2.Value = 0;
                                    }
                                }
                                break;
                            }
                        }
                    }
                }

                //Set end row 
                page.DataTable.BodyEndRow = page.DataTable.Lines.Count;


                //Handle hidden
                if (model.Elements.Exists(i => i.PivotPosition == PivotPosition.Data && (i.ShowTotal == ShowTotal.RowHidden || i.ShowTotal == ShowTotal.RowColumnHidden)))
                {
                    for (int col = 0; col < page.DataTable.ColumnCount; col++)
                    {
                        for (int row = 0; row < page.DataTable.RowCount; row++)
                        {
                            var cell = page.DataTable[row, col];
                            if (cell != null && cell.Element != null && !cell.IsTotal && !cell.IsTotalTotal && (cell.Element.ShowTotal == ShowTotal.RowHidden || cell.Element.ShowTotal == ShowTotal.RowColumnHidden))
                            {
                                page.DataTable.SetColumnHidden(col);
                                break;
                            }
                        }
                    }
                }
            }
        }


        private void buildTotals(ReportModel model)
        {
            //Numeric Row elements may also have a value in the total row
            var colTotalElements = model.GetElements(PivotPosition.Data).Where(e => e.HasColumnTotal || e.CalculationOption == CalculationOption.PercentageColumn).Union(model.GetElements(PivotPosition.Row).Where(e => e.HasColumnTotal));
            var rowTotalElements = model.GetElements(PivotPosition.Data).Where(e => e.ShowTotal == ShowTotal.Row || e.ShowTotal == ShowTotal.RowColumn || e.ShowTotal == ShowTotal.RowHidden || e.ShowTotal == ShowTotal.RowColumnHidden || e.CalculationOption == CalculationOption.PercentageRow || e.CalculationOption == CalculationOption.PercentageAll);
            var totalElements = colTotalElements.Union(rowTotalElements);
            Dictionary<string, string> compilationKeys = new Dictionary<string, string>();

            foreach (ResultPage page in model.Pages)
            {
                if (Report.Cancel) break;

                //First calculate the total of total cells for each element
                page.DataTable.TotalCells = new List<ResultTotalCell>();
                foreach (var element in totalElements)
                {
                    ResultTotalCell totalTotalCell = new ResultTotalCell() { Element = element, IsTotal = true, IsTotalTotal = true };
                    foreach (var rowLine in page.DataTable.Lines)
                    {
                        foreach (var cell in rowLine.Where(i => i.Element == element && !i.IsTitle && !i.IsTotal))
                        {
                            totalTotalCell.Cells.Add(cell);
                        }
                    }
                    totalTotalCell.Calculate();
                    page.DataTable.TotalCells.Add(totalTotalCell);
                }

                //Totals per columns
                if (colTotalElements.Count() > 0 && page.DataTable.Lines.Count > 0)
                {
                    //We add first one/several final lines (one per element)
                    var len = page.DataTable.Lines[0].Length;
                    ResultCell[] totalLine = new ResultCell[len];
                    for (int i = 0; i < len; i++)
                    {
                        if (Report.Cancel) break;
                        foreach (var element in colTotalElements)
                        {
                            ResultTotalCell totalCell = new ResultTotalCell() { Element = element, IsTotal = true, IsTotalTotal = false };
                            for (int j = 0; j < page.DataTable.Lines.Count; j++)
                            {
                                ResultCell cell = page.DataTable.Lines[j][i];
                                if (cell != null && !cell.IsTitle && element == cell.Element) totalCell.Cells.Add(cell);
                            }
                            totalCell.Calculate();

                            if (element.HasColumnTotal)
                            {
                                //Add titles if not a value
                                if (totalCell.Cells.Count == 0)
                                {
                                    if (i == 0)
                                    {
                                        totalCell.IsTitle = true;
                                        totalCell.Value = Report.Translate(model.TotalLabel);
                                        totalCell.Element = null;
                                    }
                                }
                                totalLine[i] = totalCell;
                            }

                            //Handle calculation
                            if (!totalCell.IsTitle)
                            {
                                if (element.IsNumeric && element.CalculationOption == CalculationOption.PercentageColumn)
                                {
                                    foreach (ResultCell cell in totalCell.Cells) cell.Value = totalCell.DoubleValue != 0 ? cell.DoubleValue / totalCell.DoubleValue : null;
                                    if (totalCell.Cells.Count > 0) totalCell.Value = 1;
                                }
                            }
                            //This cell is ok for one element, can break
                            if (totalCell.Cells.Count > 0) break;
                        }
                    }

                    //Add line only if a total is set (not only calculation options)
                    if (colTotalElements.Any(e => e.HasColumnTotal)) page.DataTable.Lines.Add(totalLine);
                }

                //Totals per rows
                if (rowTotalElements.Count() > 0)
                {
                    //We add first one cell for each line (one per element) -> actually we add columns
                    for (int i = page.DataTable.Lines.Count - 1; i >= 0; i--)
                    {
                        if (Report.Cancel) break;
                        bool isTotalTitleSet = false;
                        var rowLine = page.DataTable.Lines[i];
                        //Calculate the row total
                        foreach (var element in rowTotalElements)
                        {
                            ResultTotalCell totalCell = new ResultTotalCell() { Element = element, IsTotal = true, IsTotalTotal = (element.ShowTotal == ShowTotal.RowColumn && i == page.DataTable.Lines.Count - 1) };
                            totalCell.IsTitle = (i < page.DataTable.BodyStartRow);
                            bool isHeaderLine = false;
                            foreach (var cell in rowLine)
                            {
                                if (cell != null && !cell.IsTitle && element == cell.Element) totalCell.Cells.Add(cell);
                                else if (cell != null && cell.IsTitle && element == cell.Element) isHeaderLine = true;
                            }

                            totalCell.Calculate();

                            //Add the cell
                            if (element.ShowTotal == ShowTotal.Row || element.ShowTotal == ShowTotal.RowColumn || element.ShowTotal == ShowTotal.RowHidden || element.ShowTotal == ShowTotal.RowColumnHidden)
                            {
                                Array.Resize<ResultCell>(ref rowLine, rowLine.Length + 1);
                                //Add titles if not a value
                                if (totalCell.Cells.Count == 0)
                                {
                                    string value = "";
                                    if (i == 0 && !isTotalTitleSet)
                                    {
                                        if (!isHeaderLine) isTotalTitleSet = true;
                                        value = string.IsNullOrEmpty(element.TotalLabel) ? Report.Translate("Total") : Report.Translate(element.TotalLabel);
                                    }
                                    if (isHeaderLine && rowTotalElements.Count() > 1 && string.IsNullOrEmpty(element.TotalLabel)) Helper.AddValue(ref value, " ", Report.TranslateElement(element, element.DisplayNameEl));


                                    if (!string.IsNullOrEmpty(value)) totalCell.IsTitle = true;
                                    totalCell.Value = value;
                                }
                                rowLine[rowLine.Length - 1] = totalCell;
                                page.DataTable.Lines[i] = rowLine;
                            }

                            //Handle calculations
                            if (!totalCell.IsTitle)
                            {
                                if (element.IsNumeric && element.CalculationOption == CalculationOption.PercentageRow)
                                {
                                    foreach (ResultCell cell in totalCell.Cells) cell.Value = totalCell.DoubleValue != 0 ? cell.DoubleValue / totalCell.DoubleValue : null;
                                    totalCell.Value = 1;
                                }
                                else if (element.IsNumeric && element.CalculationOption == CalculationOption.PercentageAll)
                                {
                                    ResultTotalCell totalTotalCell = page.DataTable.TotalCells.FirstOrDefault(c => c.Element == element);
                                    if (totalTotalCell != null)
                                    {
                                        foreach (ResultCell cell in totalCell.Cells) cell.Value = totalTotalCell.DoubleValue != 0 ? cell.DoubleValue / totalTotalCell.DoubleValue : null;
                                        if (totalCell != totalTotalCell) totalCell.Value = totalTotalCell.DoubleValue != 0 ? totalCell.DoubleValue / totalTotalCell.DoubleValue : null;
                                    }
                                }

                                if (element.IsNumeric && i == page.DataTable.Lines.Count - 1 && element.CalculationOption != CalculationOption.No)
                                {
                                    //case of total of total cell with calc options, set value to 1
                                    totalCell.Value = 1;
                                }
                            }
                        }
                    }
                }

                //Set total totals to 1 if calculation options.
                foreach (ResultTotalCell cell in page.DataTable.TotalCells.Where(i => i.Element.CalculationOption != CalculationOption.No && i.Element.IsNumeric)) cell.Value = 1;

                //Add totals for Page and Summary tables
                if (page.PageTable != null && page.PageTable.Lines.Count == 2 && page.PageTable.Lines[0].Length > 0)
                {
                    //Add totals for pages
                    foreach (ResultCell cell in page.DataTable.TotalCells.Where(i => i.Element.ShowTotal != ShowTotal.No))
                    {
                        ResultCell[] page0 = page.PageTable.Lines[0];
                        Array.Resize<ResultCell>(ref page0, page0.Length + 1);
                        page0[page0.Length - 1] = new ResultTotalCell() { Element = cell.Element, IsTotal = true, IsTitle = true, Value = cell.Element.DisplayNameEl };
                        page.PageTable.Lines[0] = page0;

                        ResultCell[] page1 = page.PageTable.Lines[1];
                        Array.Resize<ResultCell>(ref page1, page1.Length + 1);
                        page1[page1.Length - 1] = cell;
                        page.PageTable.Lines[1] = page1;
                    }


                }
            }

            //Add totals for summary table
            if (model.Pages.Count > 1)
            {
                List<ResultTotalCell> tttCells = new List<ResultTotalCell>();

                //First titles line
                var line0 = model.SummaryTable.Lines[0];
                foreach (ResultCell cell in model.Pages[0].DataTable.TotalCells.Where(i => i.Element.ShowTotal != ShowTotal.No))
                {
                    Array.Resize<ResultCell>(ref line0, line0.Length + 1);
                    ResultTotalCell totalCell = new ResultTotalCell() { Element = cell.Element, IsTotal = true, IsTitle = true, Value = cell.Element.DisplayNameEl };
                    line0[line0.Length - 1] = totalCell;
                }
                model.SummaryTable.Lines[0] = line0;

                //Then value per page
                int index = 1;
                foreach (ResultPage page in model.Pages)
                {
                    var line = model.SummaryTable.Lines[index];
                    foreach (ResultCell cell in page.DataTable.TotalCells.Where(i => i.Element.ShowTotal != ShowTotal.No))
                    {
                        ResultTotalCell tttCell = tttCells.FirstOrDefault(i => i.Element == cell.Element);
                        if (tttCell == null)
                        {
                            tttCell = new ResultTotalCell() { Element = cell.Element, IsTotal = true, IsTotalTotal = true };
                            tttCells.Add(tttCell);
                        }

                        Array.Resize<ResultCell>(ref line, line.Length + 1);
                        line[line.Length - 1] = cell;
                        tttCell.Cells.Add(cell);
                    }
                    model.SummaryTable.Lines[index] = line;
                    index++;

                    if (index >= model.SummaryTable.Lines.Count) break;
                }

                //Final line: Total of total of total !
                ResultCell[] tttLine = new ResultCell[model.SummaryTable.Lines[0].Length];
                for (int i = 0; i < line0.Length; i++)
                {
                    if (!line0[i].IsTotal)
                    {
                        //empty cell
                        tttLine[i] = new ResultTotalCell() { Element = line0[i].Element, IsTotal = true, IsTitle = true, Value = (i == 0 ? Report.Translate(model.TotalLabel) : "") };
                    }
                    else
                    {
                        ResultTotalCell tttCell = tttCells.FirstOrDefault(cell => cell.Element == line0[i].Element);
                        if (tttCell != null)
                        {
                            tttCell.Calculate();
                            tttLine[i] = tttCell;
                        }
                    }
                }
                model.SummaryTable.BodyEndRow = model.SummaryTable.Lines.Count;
                model.SummaryTable.Lines.Add(tttLine);
            }

        }


        private void executeCellScript(ResultCell cell)
        {
            string script = cell.Element.CellScript;
            try
            {
                RazorHelper.CompileExecute(script, cell);
            }
            catch (Exception ex)
            {
                var header = $"Error got when executing Cell script for '{cell.Element.DisplayNameEl}' in model '{cell.Element.Model.Name}'\r\n";
                if (!Report.ExecutionMessages.Contains(header))
                {
                    Report.ExecutionMessages += $"{header}{ex.Message}\r\n";
                }
            }
        }

        void handleCustomScripts(ReportModel model, ResultPage page, ResultTable table, bool subTotalsOnly = false)
        {
            if (table == null) return;

            for (int row = 0; row < table.Lines.Count; row++)
            {
                var line = table.Lines[row];
                for (int col = 0; col < line.Length; col++)
                {
                    var cell = line[col];
                    if (cell.Element != null && !string.IsNullOrWhiteSpace(cell.Element.CellScript))
                    {
                        if (subTotalsOnly && !cell.IsSubTotal) continue;

                        cell.ContextRow = row;
                        cell.ContextCol = col;
                        cell.ContextTable = table;
                        cell.ContextPage = page;
                        cell.ContextModel = model;
                        if (!cell.ContextIsPageTable || (cell.ContextIsPageTable && cell.IsTitle))
                        {
                            //Do not execute the script for values of the page table as it will be done in the summary table (cells are referenced)
                            executeCellScript(cell);
                        }
                    }
                }
            }
        }

        private void handleCellScript(ReportModel model)
        {
            foreach (ResultPage page in model.Pages)
            {
                if (Report.Cancel) break;

                handleCustomScripts(model, page, page.DataTable);
                handleCustomScripts(model, page, page.PageTable);

            }
            handleCustomScripts(model, null, model.SummaryTable);
        }

        private void handleEmptyRepeated(ReportModel model)
        {
            if (model.HasEmptyRepeated)
            {
                foreach (var page in model.Pages)
                {
                    var dataTable = page.DataTable;
                    foreach (var line in page.DataTable.Lines)
                    {
                        int i = dataTable.BodyStartRow, cols = dataTable.ColumnCount;
                        string[] lastValues = new string[dataTable.ColumnCount];
                        for (int j = 0; j < cols; j++)
                        {
                            //init first values
                            var cell = dataTable[i, j];
                            if (cell.Element != null && cell.Element.EmptyRepeated)
                            {
                                lastValues[j] = cell.DisplayValue;
                            }
                        }
                        i++;

                        while (i < dataTable.BodyEndRow)
                        {
                            for (int j = 0; j < cols; j++)
                            {
                                var cell = dataTable[i, j];
                                if (cell.Element != null && cell.Element.EmptyRepeated)
                                {
                                    if (lastValues[j] == cell.DisplayValue)
                                    {
                                        cell.Value = "";
                                    }
                                    else
                                    {
                                        lastValues[j] = cell.DisplayValue;
                                    }
                                }
                            }
                            i++;
                        }
                    }
                }
            }
        }

        private void buildSubTotals(ReportModel model)
        {
            if (model.HasSubTotals)
            {
                Report.LogMessage("Processing sub-totals...");
                ResultTable summaryTable = model.SummaryTable;
                foreach (ResultPage page in model.Pages)
                {
                    if (Report.Cancel) break;

                    ResultTable dataTable = page.DataTable;
                    if (dataTable.BodyStartRow == dataTable.BodyEndRow) continue;

                    ResultTotalCell[] subTotalLine = null;
                    List<ResultTotalCell> totalCells = new List<ResultTotalCell>();
                    int i = dataTable.BodyStartRow, cols = dataTable.ColumnCount;
                    string breakValue = "";
                    while (i < dataTable.BodyEndRow)
                    {
                        string currentValue = "";
                        for (int j = 0; j < cols; j++)
                        {
                            var cell = dataTable[i, j];
                            if (cell.Element != null && cell.Element.ShowSubTotals) currentValue += cell.DisplayValue + "§";
                        }
                        if (currentValue != breakValue)
                        {
                            var newSubTotalLine = new ResultTotalCell[cols];
                            for (int j = 0; j < cols; j++)
                            {
                                var sourceCell = dataTable[i, j];
                                var newCell = new ResultTotalCell() { IsSubTotal = true, IsTotal = sourceCell.IsTotal };
                                newSubTotalLine[j] = newCell;
                                if (sourceCell.Element != null && sourceCell.Element.PivotPosition == PivotPosition.Data)
                                {
                                    totalCells.Add(newCell);
                                    newCell.Element = sourceCell.Element;
                                    newCell.FinalCssClass += " text-right";
                                    newCell.Cells.Add(sourceCell);
                                }
                            }
                            newSubTotalLine[0].Value = Report.Translate(model.SubTotalLabel);

                            if (subTotalLine != null)
                            {
                                dataTable.Lines.Insert(i, subTotalLine);
                                dataTable.BodyEndRow++;
                                i++;
                            }
                            breakValue = currentValue;
                            subTotalLine = newSubTotalLine;
                        }
                        else
                        {
                            for (int j = 0; j < cols; j++)
                            {
                                if (subTotalLine[j].Element != null && subTotalLine[j].Element.PivotPosition == PivotPosition.Data)
                                {
                                    subTotalLine[j].Cells.Add(dataTable[i, j]);
                                }
                                else if (subTotalLine[j].Element == null && dataTable[i, j].Element != null && dataTable[i, j].Element.PivotPosition == PivotPosition.Data)
                                {
                                    var sourceCell = dataTable[i, j];
                                    totalCells.Add(subTotalLine[j]);
                                    subTotalLine[j].Element = sourceCell.Element;
                                    subTotalLine[j].FinalCssClass += " text-right";
                                    subTotalLine[j].Cells.Add(sourceCell);
                                }
                            }
                        }
                        i++;
                    }
                    dataTable.Lines.Insert(i, subTotalLine);
                    foreach (var cell in totalCells) cell.Calculate();
                    dataTable.BodyEndRow++;
                }

                //Handle cell scripts for sub-totals
                foreach (ResultPage page in model.Pages)
                {
                    if (Report.Cancel) break;
                    //Rebuild statistics with subtotals
                    page.DataTable.Statistics.Clear();
                    handleCustomScripts(model, page, page.DataTable, true);
                }
            }
        }

        private void handleFinalScript(ReportModel model)
        {
            model.ExecuteLoadScript(model.FinalScript, "Final Script", model);
        }

        private void buildNoAxisSerie(ResultPage page, ResultData data)
        {
            var firstData = data.Data.First(i => i.Element.IsSerie);
            firstData.Element.AxisUseValues = false;
            ResultSerie serie = page.Series.FirstOrDefault();
            if (serie == null)
            {
                serie = new ResultSerie() { Element = firstData.Element, SplitterValues = "", SplitterCells = new ResultCell[0] { } };
                page.Series.Add(serie);
            }

            int dimIndex = 0;
            foreach (var dataCell in data.Data.Where(i => i.Element.IsSerie))
            {
                if (page.PrimaryXDimensions.Count == dimIndex)
                {
                    var newXValue = new ResultCell() { Value = dataCell.Element.DisplayNameElTranslated, Element = dataCell.Element };
                    page.PrimaryXDimensions.Add(new ResultCell[1] { newXValue });
                }
                var xPrimaryDimensions = page.PrimaryXDimensions[dimIndex++];
                ResultSerieValue serieValue = serie.Values.FirstOrDefault(i => i.XDimensionValues == xPrimaryDimensions);
                if (serieValue == null)
                {
                    serieValue = new ResultSerieValue() { XDimensionValues = xPrimaryDimensions };
                    serieValue.Yvalue = new ResultTotalCell() { Element = firstData.Element, IsSerie = true };
                    serie.Values.Add(serieValue);
                }

                serieValue.Yvalue.Cells.Add(new ResultCell() { Element = firstData.Element, Value = dataCell.Value, ContextRow = dataCell.ContextRow, ContextCol = dataCell.ContextCol });
            }
        }

        private void buildSeries(ReportModel model)
        {
            foreach (ResultPage page in model.Pages)
            {
                if (Report.Cancel) break;
                model.ExecEChartsChartType = "";
                model.ExecChartJSType = "";
                model.ExecPlotlyChartType = "";
                page.ChartInitDone = false;

                foreach (List<ResultData> datas in page.Datas.Values)
                {
                    if (Report.Cancel) break;

                    foreach (ResultData data in datas)
                    {
                        if (Report.Cancel) break;

                        ResultCell[] xPrimaryDimensions = GetXSerieCells(AxisType.Primary, data.Row, data.Column, model);
                        ResultCell[] xSecondaryDimensions = GetXSerieCells(AxisType.Secondary, data.Row, data.Column, model);

                        if (xPrimaryDimensions.Length == 0 && xSecondaryDimensions.Length == 0)
                        {
                            //No axis handling: Create only one serie based on element names
                            buildNoAxisSerie(page, data);
                            break;
                        }

                        int primaryIndex = FindDimension(xPrimaryDimensions, page.PrimaryXDimensions);
                        xPrimaryDimensions = page.PrimaryXDimensions[primaryIndex];
                        setSubReportNavigation(xPrimaryDimensions, data.Hidden);

                        int secondaryIndex = FindDimension(xSecondaryDimensions, page.SecondaryXDimensions);
                        xSecondaryDimensions = page.SecondaryXDimensions[secondaryIndex];
                        setSubReportNavigation(xSecondaryDimensions, data.Hidden);

                        ResultCell[] primarySplitterCells = GetSplitterSerieCells(AxisType.Primary, data.Row, data.Column, model);
                        string primarySplitterValues = Helper.ConcatCellValues(primarySplitterCells, ",");
                        ResultCell[] secondarySplitterCells = GetSplitterSerieCells(AxisType.Secondary, data.Row, data.Column, model);
                        string secondarySplitterValues = Helper.ConcatCellValues(secondarySplitterCells, ",");

                        foreach (var dataCell in data.Data.Where(i => i.Element.IsSerie))
                        {
                            var serieElement = dataCell.Element;
                            ResultCell[] xValues = (serieElement.XAxisType == AxisType.Primary ? xPrimaryDimensions : xSecondaryDimensions);
                            string splitterValue = (serieElement.XAxisType == AxisType.Primary ? primarySplitterValues : secondarySplitterValues);
                            ResultCell[] splitterCells = (serieElement.XAxisType == AxisType.Primary ? primarySplitterCells : secondarySplitterCells);
                            ResultSerie serie = page.Series.FirstOrDefault(i => i.Element == serieElement && i.SplitterValues == splitterValue);
                            if (serie == null)
                            {
                                serie = new ResultSerie() { Element = serieElement, SplitterValues = splitterValue, SplitterCells = splitterCells };
                                page.Series.Add(serie);
                            }

                            ResultSerieValue serieValue = serie.Values.FirstOrDefault(i => i.XDimensionValues == xValues);
                            if (serieValue == null)
                            {
                                serieValue = new ResultSerieValue() { XDimensionValues = xValues };
                                serieValue.Yvalue = new ResultTotalCell() { Element = serieElement, IsSerie = true };
                                serie.Values.Add(serieValue);
                            }
                            serieValue.Yvalue.Cells.Add(new ResultCell() { Element = serieElement, Value = dataCell.Value, ContextRow = dataCell.ContextRow, ContextCol = dataCell.ContextCol });
                        }
                    }
                }
            }

            //Calculate the serie values
            foreach (ResultPage page in model.Pages)
            {
                if (Report.Cancel) break;
                foreach (var serie in page.Series)
                {
                    foreach (var serieValue in serie.Values)
                    {
                        //Classic calculation
                        serieValue.Yvalue.Calculate();
                        if (!string.IsNullOrEmpty(serieValue.Yvalue.Element.CellScript))
                        {
                            //Cell script option
                            serieValue.Yvalue.ProcessContext();
                            serieValue.Yvalue.ContextTable = page.DataTable;
                            serieValue.Yvalue.ContextPage = page;
                            serieValue.Yvalue.ContextModel = model;
                            executeCellScript(serieValue.Yvalue);
                        }
                    }
                }
            }
        }


        private void initialSort(ReportModel model)
        {
            model.UpdateFinalSortOrders();
            foreach (var page in model.Pages)
            {
                //If we have rows and columns ...
                if (page.Rows.Count > 0 && page.Columns.Count > 0)
                {
                    if (ResultCell.ShouldSort(page.Rows)) page.Rows.Sort(ResultCell.CompareCells);
                    if (ResultCell.ShouldSort(page.Columns)) page.Columns.Sort(ResultCell.CompareCells);
                }
            }
        }


        private void finalSort(ReportModel model)
        {
            model.UpdateFinalSortOrders();
            foreach (var page in model.Pages)
            {
                //Sort also series axis
                if (model.HasSerie)
                {
                    if (ResultCell.ShouldSort(page.PrimaryXDimensions)) page.PrimaryXDimensions.Sort(ResultCell.CompareCells);
                    if (ResultCell.ShouldSort(page.SecondaryXDimensions)) page.SecondaryXDimensions.Sort(ResultCell.CompareCells);

                    if (page.Series.Count > 0 && page.Series[0].SplitterCells != null)
                    {
                        if (ResultCell.ShouldSort(page.Series[0].SplitterCells)) page.Series.Sort(ResultSerie.CompareSeries);
                    }
                }
            }
        }

        int FindDimension(ResultCell[] valuesToFind, List<ResultCell[]> valuesList)
        {
            for (int i = valuesList.Count - 1; i >= 0; i--)
            {
                if (!IsDifferent(valuesList[i], valuesToFind))
                {
                    return i;
                }
            }
            //Not found, add it to the list
            valuesList.Add(valuesToFind);
            return valuesList.Count - 1;
        }


        bool IsDifferent(ResultCell[] values1, ResultCell[] values2)
        {
            bool result = false;
            if (values1.Length != values2.Length) result = true;
            else
            {
                for (int i = 0; i < values1.Length; i++)
                {
                    if (values1[i].Value.ToString() != values2[i].Value.ToString())
                    {
                        result = true;
                        break;
                    }
                }
            }

            return result;
        }

        ResultCell[] GetHeaderCells(PivotPosition position, ReportModel model)
        {
            return
            (from element in model.Elements
             where element.PivotPosition == position && !element.IsForNavigation
             select new ResultCell() { Element = element, IsTitle = true, Value = element.DisplayNameEl }).ToArray();
        }


        ResultCell[] GetResultCells(ReportElement[] elements, DataRow row)
        {
            ResultCell[] result = new ResultCell[elements.Length];
            for (int i = 0; i < elements.Length; i++)
            {
                result[i] = new ResultCell() { Element = elements[i], Value = row[elements[i].SQLColumnName] };
            }
            return result.ToArray();
        }

        ResultCell[] GetResultCells(PivotPosition position, DataRow row, ReportModel model)
        {
            ReportElement[] elements = model.Elements.Where(i => i.PivotPosition == position).ToArray();
            return GetResultCells(elements, row);
        }


        ResultCell[] GetResultCells(ReportElement[] elements, ResultCell[] row, ResultCell[] col)
        {
            ResultCell[] result = new ResultCell[elements.Length];
            for (int i = 0; i < elements.Length; i++)
            {
                ResultCell val = row.FirstOrDefault(v => v.Element == elements[i]);
                if (val == null) val = col.FirstOrDefault(v => v.Element == elements[i]);
                result[i] = new ResultCell() { Element = elements[i], Value = val.Value };
            }
            return result.ToArray();
        }

        ResultCell[] GetXSerieCells(AxisType xAxisType, ResultCell[] row, ResultCell[] col, ReportModel model)
        {
            ReportElement[] elements = model.GetXElements(xAxisType).ToArray();
            return GetResultCells(elements, row, col);
        }

        ResultCell[] GetSplitterSerieCells(AxisType xAxisType, ResultCell[] row, ResultCell[] col, ReportModel model)
        {
            ReportElement[] elements = model.GetSplitterElements(xAxisType).ToArray();
            return GetResultCells(elements, row, col);
        }


        /// <summary>
        /// Process the report result for the current output: execute the pre/post scripts and the output device processing
        /// </summary>
        public void ProcessOutput()
        {
            if (Report.OutputToExecute != null)
            {
                ReportOutput output = Report.OutputToExecute;
                try
                {
                    Report.LogMessage("Processing result file for output '{0}'", output.Name);

                    if (!string.IsNullOrEmpty(output.PreScript))
                    {
                        Report.LogMessage("Executing Pre-Execution script.");
                        RazorHelper.CompileExecute(output.PreScript, output);
                        if (Report.Cancel)
                        {
                            output.Information = Report.Translate("The report output generation has been cancelled.");
                            Report.LogMessage("The report output generation has been cancelled.");
                        }
                    }

                    if (!Report.Cancel)
                    {
                        bool hasRecords = Report.Models.Exists(i => i.ResultTable != null && i.ResultTable.Rows.Count > 0);
                        if (!hasRecords && output.CancelIfNoRecords)
                        {
                            output.Information = Report.Translate("No records. The report output generation has been cancelled.");
                            Report.LogMessage("No records. The report output generation has been cancelled.");
                            Report.Cancel = true;
                        }
                    }

                    if (!Report.Cancel)
                    {
                        output.Device.Process(Report);
                        if (!string.IsNullOrEmpty(output.PostScript))
                        {
                            Report.LogMessage("Executing Post-execution script.");
                            RazorHelper.CompileExecute(output.PostScript, output);
                        }
                    }
                }
                catch (TemplateCompilationException ex)
                {
                    Report.Cancel = true;
                    SetError("Compilation error when parsing execution scripts for the output '{0}':\r\n{1}", output.Name, Helper.GetExceptionMessage(ex));
                }
                catch (Exception ex)
                {
                    Report.Cancel = true;
                    var extraMessage = "";
                    if (ex.InnerException != null) extraMessage += "\r\n" + ex.InnerException.Message;
                    if (output.Device is OutputEmailDevice) extraMessage += string.Format("\r\n\r\nUsing the Server Manager, check the configuration of the device: '{0}'", output.Device.FullName);

                    SetError("Error processing output '{0}'\r\n{1}{2}", output.Name, ex.Message, extraMessage);
                }
                finally
                {
                    if (Report.Cancel) Report.ResultFilePath = null;
                }
            }
        }

        /// <summary>
        /// Return the report of a given schedule GUID
        /// </summary>
        public static Report GetScheduledReport(Microsoft.Win32.TaskScheduler.TaskFolder taskFolder, string reportPath, string reportGUID, string scheduleGUID, Repository repository)
        {
            Report report = null;
            if (File.Exists(reportPath)) report = Report.LoadFromFile(reportPath, repository);

            if (!File.Exists(reportPath) || (report != null && report.GUID != reportGUID))
            {
                //Report has been moved or renamed: search report from its GUID in the report folder
                report = repository.FindReport(repository.ReportsFolder, reportGUID);
                if (report == null)
                {
                    //Remove the schedules of the report
                    foreach (var oldTask in taskFolder.GetTasks().Where(i => i.Definition.RegistrationInfo.Source != null && i.Definition.RegistrationInfo.Source.EndsWith(scheduleGUID)))
                    {
                        taskFolder.DeleteTask(oldTask.Name);
                    }
                }
            }
            return report;
        }


        /// <summary>
        /// Return the report of a given schedule GUID
        /// </summary>
        public static ReportSchedule GetReportSchedule(Microsoft.Win32.TaskScheduler.TaskFolder taskFolder, Report report, string scheduleGUID)
        {
            ReportSchedule schedule = report.Schedules.FirstOrDefault(i => i.GUID == scheduleGUID);
            if (schedule == null)
            {
                //Remove the schedule
                foreach (var oldTask in taskFolder.GetTasks().Where(i => i.Definition.RegistrationInfo.Source != null && i.Definition.RegistrationInfo.Source.EndsWith(scheduleGUID)))
                {
                    taskFolder.DeleteTask(oldTask.Name);
                }
            }
            return schedule;
        }

        static void InitReportSchedule(string scheduleGUID, string reportPath, out Report report, out ReportSchedule schedule)
        {
            report = null;
            if (string.IsNullOrEmpty(scheduleGUID)) throw new Exception("No schedule GUID specified !\r\n");
            Repository repository = Repository.Instance;

            if (string.IsNullOrEmpty(reportPath))
            {
                var taskService = new Microsoft.Win32.TaskScheduler.TaskService();
                var taskFolder = taskService.RootFolder.SubFolders.FirstOrDefault(i => i.Name == repository.Configuration.TaskFolderName);
                if (taskFolder == null) throw new Exception(string.Format("Unable to find schedule task folder '{0}'\r\nCheck your configuration...", repository.Configuration.TaskFolderName));

                var task = taskFolder.GetTasks().FirstOrDefault(i => i.Definition.RegistrationInfo.Source.EndsWith(scheduleGUID));
                if (task == null) throw new Exception(string.Format("Unable to find schedule '{0}'\r\n", scheduleGUID));

                reportPath = ReportSchedule.GetTaskSourceDetail(task.Definition.RegistrationInfo.Source, 0);
                var reportGUID = ReportSchedule.GetTaskSourceDetail(task.Definition.RegistrationInfo.Source, 1);
                report = GetScheduledReport(taskFolder, reportPath, reportGUID, scheduleGUID, repository);

                if (report == null) throw new Exception(string.Format("Unable to find report '{0}' for schedule '{1}'\r\nReport schedules have been deleted...", reportGUID, scheduleGUID));

                schedule = GetReportSchedule(taskFolder, report, scheduleGUID);
                if (schedule == null) throw new Exception(string.Format("Unable to find schedule '{0}' in report '{1}'.\r\nSchedule has been deleted", scheduleGUID, report.FilePath));
            }
            else
            {
                if (File.Exists(reportPath)) report = Report.LoadFromFile(reportPath, repository);
                if (report == null) throw new Exception(string.Format("Unable to find report '{0}' for schedule '{1}'\r\nReport schedules have been deleted...", reportPath, scheduleGUID));

                schedule = report.Schedules.FirstOrDefault(i => i.GUID == scheduleGUID);
            }
        }

        /// <summary>
        /// If the Security Provider is executed for the scheduled outputs (SealSecurity.ProviderForScheduledOutputs), the 'User name' of the output is authenticated without password
        /// to get his groups and properties. If the authentication fails, the output uses its 'User name' and 'User groups'.
        /// </summary>
        static void InitScheduleSecurityContext(Report report, ReportSchedule schedule)
        {
            var output = schedule.Output;
            var security = report.Repository.Security;
            if (!security.ProviderForScheduledOutputs || output == null || string.IsNullOrWhiteSpace(output.UserName)) return;

            var user = new SecurityUser(security) { WebUserName = output.UserName, ForSchedule = true };
            user.Authenticate();
            if (!user.IsAuthenticated)
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, string.Format("Schedule '{0}': the user '{1}' of the output has not been authenticated by the Security Provider, the output is generated with its user name and groups.\r\n{2}", schedule.Name, output.UserName, user.Error));
                return;
            }
            report.SecurityContext = user;
        }

        /// <summary>
        /// Execute a report schedule
        /// </summary>
        public static void ExecuteReportSchedule(string scheduleGUID, string reportPath, Report refReport = null)
        {
            try
            {
                Report report;
                ReportSchedule schedule;
                bool useSealScheduler = Repository.Instance.UseSealScheduler;
                if (useSealScheduler)
                {
                    if (!string.IsNullOrEmpty(reportPath) && File.Exists(reportPath)) refReport = Report.LoadFromFile(reportPath, Repository.Instance);

                    if (refReport == null)
                    {
                        //outer process, use the GUID to find the schedule
                        var sealSchedule = SealReportScheduler.LoadSealSchedule(scheduleGUID);
                        if (sealSchedule == null) throw new Exception($"Unable to find schedule GUID '{scheduleGUID}'");
                        refReport = SealReportScheduler.GetScheduledReport(sealSchedule);
                        if (refReport == null) throw new Exception($"Unable to find report for schedule GUID '{scheduleGUID}'");
                    }
                    report = refReport;
                    schedule = refReport.Schedules.FirstOrDefault(i => i.GUID == scheduleGUID);
                    if (schedule == null) throw new Exception($"Unable to find schedule for schedule GUID '{scheduleGUID}'");
                }
                else
                {
                    InitReportSchedule(scheduleGUID, reportPath, out report, out schedule);
                }

                //Web schedule: executed with the security context of its owner, authenticated by the Security Provider
                SealSchedule webSchedule = schedule.IsWebSchedule ? schedule.SealSchedule : null;
                SecurityUser webScheduleOwner = null;
                if (webSchedule != null)
                {
                    try
                    {
                        webScheduleOwner = webSchedule.AuthenticateOwner(report);
                    }
                    catch (Exception ex)
                    {
                        Helper.WriteLogEntryScheduler(EventLogEntryType.Error, string.Format("The web schedule '{0}' ({1}) is disabled:\r\n{2}", schedule.Name, webSchedule.FilePath, ex.Message));
                        webSchedule.Enabled = false;
                        saveWebScheduleExecution(webSchedule, ex.Message);
                        return;
                    }
                }

                //Limits of the schedules: this execution is skipped, the schedule stays enabled for its next date
                var refusal = report.Repository.Configuration.CheckSchedule(report, useSealScheduler ? schedule.SealSchedule : null, ScheduleCheckMoment.Execution, webScheduleOwner);
                if (refusal != null)
                {
                    Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, string.Format("Execution of schedule '{0}' skipped:\r\n{1}", schedule.Name, refusal));
                    if (webSchedule != null) saveWebScheduleExecution(webSchedule, refusal);
                    return;
                }

                string lastError = "";
                int lastDuration = -1;
                //Start of the successful execution, used by the date keyword 'LastExecution'
                DateTime successfulExecution = DateTime.MinValue;

                Helper.WriteLogEntryScheduler(EventLogEntryType.Information, string.Format("Starting execution of schedule '{0} ({1})'.\r\nReport '{2}'\r\nUser '{3}\\{4}'", schedule.Name, scheduleGUID, report.FilePath, Environment.UserDomainName, Environment.UserName));
                int retries = schedule.ErrorNumberOfRetries + 1;
                bool isFirst = true;
                while (--retries >= 0)
                {
                    if (!isFirst)
                    {
                        //reload for a retry
                        if (useSealScheduler)
                        {
                            report = Report.LoadFromFile(refReport.FilePath, Repository.Instance);
                            if (webSchedule != null) webSchedule.InjectWebSchedule(report);
                            schedule = report.Schedules.FirstOrDefault(i => i.GUID == scheduleGUID);
                        }
                        else
                        {
                            InitReportSchedule(scheduleGUID, reportPath, out report, out schedule);
                        }
                    }
                    isFirst = false;

                    if (webScheduleOwner != null) report.SecurityContext = webScheduleOwner;
                    else if (!schedule.IsTasksSchedule) InitScheduleSecurityContext(report, schedule);

                    ReportExecution reportExecution = new ReportExecution() { Report = report };
                    report.ExecutionContext = ReportExecutionContext.TaskScheduler;
                    report.CurrentScheduleGUID = scheduleGUID;
                    if (!schedule.IsTasksSchedule)
                    {
                        report.OutputToExecute = schedule.Output;
                        if (report.OutputToExecute == null) throw new Exception("No output defined for the schedule");
                        report.CurrentViewGUID = report.OutputToExecute.ViewGUID;
                    }
                    else
                    {
                        report.CurrentViewGUID = report.ViewGUID;
                    }

                    var executionStart = DateTime.Now;
                    bool stopped = false;
                    reportExecution.Execute();
                    if (!useSealScheduler) schedule.SynchronizeTask();

                    while (report.IsExecuting)
                    {
                        if (useSealScheduler && !SealReportScheduler.Running)
                        {
                            Helper.WriteLogEntryScheduler(EventLogEntryType.Information, string.Format("Schedule '{0}': Cancelling report execution...", schedule.Name));
                            report.CancelExecution();
                            stopped = true;
                            break;
                        }
                        Thread.Sleep(100);
                    }

                    //Audit (a successful execution is not audited if the schedule says so)
                    if (schedule.AuditExecutions || report.HasErrors) Audit.LogReportAudit(report, schedule);
                    lastDuration = Convert.ToInt32(report.ExecutionFullDuration.TotalSeconds);

                    if (report.HasErrors)
                    {
                        lastError = report.ExecutionErrors;
                        string errorMessage = string.Format("Error: Schedule '{0}' has been executed with errors.\r\nReport '{1}'\r\n{2}\r\n", schedule.Name, report.FilePath, report.ExecutionErrors);
                        if (schedule.ErrorNumberOfRetries > 0)
                        {
                            if (schedule.ErrorNumberOfRetries != retries) errorMessage += string.Format("Retry number {0} of {1}.\r\n", schedule.ErrorNumberOfRetries - retries, schedule.ErrorNumberOfRetries, report.ExecutionMessages);
                            else errorMessage += string.Format("The schedule will have up to {0} retries every {1} minute(s).\r\n", schedule.ErrorNumberOfRetries, schedule.ErrorMinutesBetweenRetries);
                        }
                        errorMessage += "\r\n" + report.ExecutionMessages;
                        Helper.WriteLogEntryScheduler(EventLogEntryType.Error, errorMessage);
                        if (!string.IsNullOrEmpty(schedule.ErrorEmailTo) &&
                            (schedule.ErrorEmailSendMode == FailoverEmailMode.All ||
                            (schedule.ErrorEmailSendMode == FailoverEmailMode.First && retries == schedule.ErrorNumberOfRetries) ||
                            (schedule.ErrorEmailSendMode == FailoverEmailMode.Last && retries == 0))
                            )
                        {
                            //error email
                            string subject = Helper.IfNullOrEmpty(schedule.ErrorEmailSubject, string.Format("Report Execution Error '{0}'", report.ExecutionName));
                            report.Repository.SendNotificationEmail(schedule.ErrorEmailFrom, schedule.ErrorEmailTo, subject, false, errorMessage);
                        }

                        if (retries > 0)
                        {
                            //wait a while before retrying
                            string message = string.Format("Retrying execution of schedule '{0}' of report '{1}'.\r\nRetry number {2} of {3}.", schedule.Name, report.FilePath, schedule.ErrorNumberOfRetries - retries + 1, schedule.ErrorNumberOfRetries);
                            var newDate = DateTime.Now.AddMinutes(schedule.ErrorMinutesBetweenRetries);
                            report = null;
                            schedule = null;
                            while (DateTime.Now < newDate)
                            {
                                if (useSealScheduler && !SealReportScheduler.Running)
                                {
                                    retries = 0;
                                    message = string.Format("Schedule '{0}': Cancelling report execution retries...", scheduleGUID); ;
                                    break;
                                }
                                Thread.Sleep(1000);
                            }
                            Helper.WriteLogEntryScheduler(EventLogEntryType.Information, message);
                        }
                    }
                    else
                    {
                        lastError = "";
                        //A result without records cancelled by 'Cancel if no records' is a successful execution, not a stop of the scheduler
                        if (!stopped) successfulExecution = executionStart;
                        Helper.WriteLogEntryScheduler(EventLogEntryType.Information, string.Format("Schedule '{0}' has been executed\r\nReport '{1}", schedule.Name, report.FilePath));

                        if (!string.IsNullOrEmpty(schedule.NotificationEmailTo) && !report.Cancel)
                        {
                            //information email
                            string subject = Helper.IfNullOrEmpty(schedule.NotificationEmailSubject, string.Format("Report Execution '{0}'", report.ExecutionName));
                            string body = Helper.IfNullOrEmpty(schedule.NotificationEmailBody, "The report has been executed successfully.");
                            report.Repository.SendNotificationEmail(schedule.NotificationEmailFrom, schedule.NotificationEmailTo, subject, false, body);
                        }
                        break;
                    }
                }

                if (webSchedule != null) saveWebScheduleExecution(webSchedule, lastError, lastDuration, successfulExecution);

                FileHelper.PurgeTempApplicationDirectory();
            }
            catch (Exception ex)
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Error, string.Format("Error got when executing schedule '{0}':\r\n{1}\r\n\r\n{2}", scheduleGUID, ex.Message, ex.StackTrace));
            }
        }

        /// <summary>
        /// Save the result of the last execution in the web schedule file. The next execution is also calculated as the file may be saved by an outer process.
        /// </summary>
        static void saveWebScheduleExecution(SealSchedule webSchedule, string lastError, int lastDuration = -1, DateTime successfulExecution = default)
        {
            try
            {
                webSchedule.LastExecution = DateTime.Now;
                if (successfulExecution != DateTime.MinValue) webSchedule.LastSuccessfulExecution = successfulExecution;
                webSchedule.LastError = lastError;
                webSchedule.LastDuration = lastDuration;
                webSchedule.CalculateNextExecution();
                webSchedule.SaveToFile();
            }
            catch (Exception ex)
            {
                //e.g. schedule modified by its owner during the execution
                Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, string.Format("Unable to save the execution of the web schedule '{0}':\r\n{1}", webSchedule.FilePath, ex.Message));
            }
        }

        /// <summary>
        /// Generate the HTML result of the current execution. If filePath is not specified, a unique file is created in the generation folder.
        /// </summary>
        public string GenerateHTMLResult(bool isPrint = false, string filePath = null)
        {
            Report.IsNavigating = false;

            var originalFromMenu = Report.OnlyBody;
            var originalFormat = Report.Format;
            string newPath = string.IsNullOrEmpty(filePath) ?
                FileHelper.GetUniqueFileName(Path.Combine(Report.GenerationFolder, Path.GetFileNameWithoutExtension(Report.ResultFileName) + ".html"), "", true) :
                prepareResultFile(filePath);

            Parameter paginationParameter = Report.ExecutionView.Parameters.FirstOrDefault(i => i.Name == Parameter.ServerPaginationParameter);
            bool initialValue = (paginationParameter != null ? paginationParameter.BoolValue : false);
            try
            {
                Report.Format = isPrint ? ReportFormat.print : ReportFormat.html;
                Report.OnlyBody = false;
                if (paginationParameter != null) paginationParameter.BoolValue = false;
                Report.Status = ReportStatus.RenderingResult;
                executeTasks(ExecutionStep.BeforeRendering);
                string result = Render();
                File.WriteAllText(newPath, result.Trim(), Encoding.UTF8);
                Report.HTMLResultFilePath = newPath;
                executeTasks(ExecutionStep.AfterRendering);
            }
            finally
            {
                Report.OnlyBody = originalFromMenu;
                Report.Format = originalFormat;
                if (paginationParameter != null) paginationParameter.BoolValue = initialValue;
                Report.Status = ReportStatus.Executed;
                Debug.WriteLine(string.Format("GenerateHTMLResult {0} {1}", Report.Status, Report.ExecutionGUID));
            }
            return newPath;
        }

        /// <summary>
        /// Generate the HTML Print result of the current execution
        /// </summary>
        public string GeneratePrintResult()
        {
            return GenerateHTMLResult(true);
        }

        /// <summary>
        /// Create the directory of an explicit result path and an empty result file (the renderers check the file content to know if they have produced it)
        /// </summary>
        string prepareResultFile(string filePath)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(filePath, "");
            return filePath;
        }

        private Task<string> GenerateResultAsync(ReportFormat format, string filePath = null)
        {
            //Enable/Disable Tabs from result options
            var activeTabs = Report.ResultOptionParameters.FirstOrDefault(i => i.ResultOptionName == Parameter.ResultOptionNameTabs);
            if (activeTabs != null && !string.IsNullOrEmpty(activeTabs.Value))
            {
                foreach (var v in Report.AllViews.Where(i => i.TemplateName == ReportViewTemplate.TabPageName))
                {
                    v.Enabled = (activeTabs.MultipleEnumValues.Contains(v.Name));
                }
            }

            if (format == ReportFormat.html) return Task.FromResult(GenerateHTMLResult(false, filePath));
            else if (format == ReportFormat.print) return Task.FromResult(GenerateHTMLResult(true, filePath));

            Report.IsNavigating = false;
            var originalFormat = Report.Format;
            try
            {
                Report.Format = format;
                Report.ResultFilePath = string.IsNullOrEmpty(filePath) ?
                    FileHelper.GetUniqueFileName(Path.Combine(Report.GenerationFolder, Path.GetFileNameWithoutExtension(Report.ResultFileName)), "." + Report.ResultExtension, true) :
                    prepareResultFile(filePath);
                Report.HTMLResultFilePath = "";
                Report.Status = ReportStatus.RenderingResult;
                executeTasks(ExecutionStep.BeforeRendering);

                checkHTMLPrintResult();

                string result = Report.ExecutionView.Parse();
                //Check that the file has not been done by the Renderer
                if (Report.Renderer == null || string.IsNullOrEmpty(File.ReadAllText(Report.ResultFilePath).Trim()))
                {
                    File.WriteAllText(Report.ResultFilePath, getResultFileContent(result), Report.ResultFileEncoding);
                }
                executeTasks(ExecutionStep.AfterRendering);
            }
            finally
            {
                Report.Format = originalFormat;
                Report.Status = ReportStatus.Executed;
                Debug.WriteLine(string.Format("ExportResult {0} {1}", Report.Status, Report.ExecutionGUID));
            }

            return Task.FromResult(Report.ResultFilePath);
        }

        /// <summary>
        /// Generate the result of the current execution in a given format and returns the path of the generated file, created in the generation folder.
        /// The same execution can be used to generate several formats (e.g. Excel then PDF) without executing the report again,
        /// but the calls must be sequential: the report execution state (format, result file path) is shared, so do not generate several formats in parallel.
        /// </summary>
        public string GenerateResult(ReportFormat format)
        {
            return GenerateResult(format, null);
        }

        /// <summary>
        /// Generate the result of the current execution in a given format to an explicit file path (its directory is created if necessary, an existing file is overwritten) and returns this path.
        /// This allows the caller to control the result location instead of the generation folder. The calls must be sequential (see GenerateResult(ReportFormat)).
        /// The intermediate files of a conversion (e.g. the HTML rendered for a PDF conversion) are still created in the generation folder.
        /// </summary>
        public string GenerateResult(ReportFormat format, string filePath)
        {
            var result = Task.Run(() => GenerateResultAsync(format, filePath));
            return result.Result;
        }

        /// <summary>
        /// Dynamic enum values selected during the report execution
        /// </summary>
        public Dictionary<MetaEnum, List<string>> CurrentEnumValues = new Dictionary<MetaEnum, List<string>>();

        /// <summary>
        /// Update the current selected enum values during the report execution
        /// </summary>
        public ReportRestriction UpdateEnumValues(string enumId, string values)
        {
            var restriction = Report.ExecutionCommonRestrictions.FirstOrDefault(i => i.OptionValueHtmlId == enumId);
            if (restriction == null) restriction = Report.AllExecutionRestrictions.OrderBy(i => i.GUID).FirstOrDefault(i => i.OptionValueHtmlId == enumId); //If restriction is part of a View
            if (restriction != null && restriction.EnumRE != null)
            {
                saveInitialRestrictions();
                if (!CurrentEnumValues.ContainsKey(restriction.EnumRE)) CurrentEnumValues.Add(restriction.EnumRE, null);
                //Build the SQL value
                restriction.EnumValues.Clear();
                if (values == null) values = "";
                foreach (var v in values.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n').Where(i => !string.IsNullOrEmpty(i)))
                {
                    foreach (var ev in restriction.MetaEnumValuesRE)
                    {
                        if (restriction.OptionHtmlId + ev.HtmlId == v) restriction.EnumValues.Add(ev.Id);
                    }
                }
                //First: SQL, Second: Script for list for Script dependencies
                CurrentEnumValues[restriction.EnumRE] = new List<string> { restriction.EnumSQLValue, restriction.EnumLINQValue };
            }
            return restriction;
        }

        /// <summary>
        /// Return the new enum values with a filter applied
        /// </summary>
        public string GetEnumValues(string enumId, string filter)
        {
            var restriction = Report.ExecutionCommonRestrictions.FirstOrDefault(i => i.OptionValueHtmlId == enumId);
            if (restriction == null) restriction = Report.AllExecutionRestrictions.OrderBy(i => i.GUID).FirstOrDefault(i => i.OptionValueHtmlId == enumId); //If restriction is part of a View
            var result = new StringBuilder();
            if (restriction != null && restriction.EnumRE != null)
            {
                var enumRE = restriction.EnumRE;

                //Set current restrictions
                foreach (var r in Report.AllExecutionRestrictions.Where(i => i.EnumRE != null))
                {
                    r.SetEnumHtmlIds();
                    if (!CurrentEnumValues.ContainsKey(r.EnumRE))
                    {
                        CurrentEnumValues.Add(r.EnumRE, null);
                        //First: SQL, Second: Script for list for Script dependencies
                        CurrentEnumValues[r.EnumRE] = new List<string> { r.EnumSQLValue, r.EnumLINQValue };
                    }
                }

                var values = new List<MetaEV>();
                if (filter == null) filter = ""; //An empty filter is posted as null by the web server (list with dependencies requested when the popup opens)
                //A list with dependencies is built as soon as one of the lists it depends on has a value (e.g. the communes of the region chosen), even if the filter typed is shorter than the characters required: the text typed then refines it
                bool hasDependencyValue = enumRE.HasDependencies && (enumRE.FilterChars == 0 || Report.AllExecutionRestrictions.Any(i => i.EnumRE != null && i.EnumValues.Count > 0 && enumRE.DependencyNames.Contains(i.EnumRE.Name)));
                if ((enumRE.FilterChars > 0 && filter.Length >= enumRE.FilterChars) || (hasDependencyValue && CurrentEnumValues.Count > 0))
                {
                    values = enumRE.GetSubSetValues(filter, CurrentEnumValues);
                    if (enumRE.IsLoadOnDemand)
                    {
                        //List loaded on demand: the values found are added to the list, so the value chosen is found when the form is posted
                        enumRE.AddValues(values);
                        restriction.SetEnumHtmlIds();
                    }
                }

                //Apply auto filter if any
                if (values.Count == 0 && enumRE.FilterChars > 0 && filter.Length >= enumRE.FilterChars && string.IsNullOrEmpty(enumRE.SqlDisplay) && string.IsNullOrEmpty(enumRE.ScriptDisplay))
                {
                    foreach (var enumDef in restriction.MetaEnumValuesRE)
                    {
                        var display = restriction.GetEnumDisplayValue(enumDef.Id).ToLower();
                        if (display.Contains(filter.ToLower()))
                        {
                            values.Add(enumDef);
                        }
                    }
                }

                var enumValues = restriction.MetaEnumValuesRE;
                //List loaded on demand: keep the order of the SQL (the list also holds the values of the previous searches)
                var displayed = enumRE.IsLoadOnDemand ?
                    values.Select(v => v.Id).Distinct().Select(id => enumValues.FirstOrDefault(i => i.Id == id)).Where(i => i != null) :
                    enumValues.Where(i => values.Exists(j => i.Id == j.Id));
                foreach (var enumDef in displayed)
                {
                    //Collapse newlines to a space: a raw CR/LF would break this JSON string (and a <br> in the
                    //rebuilt <option> would blank the bootstrap-select menu), so keep the label single-line.
                    var display = restriction.GetEnumDisplayValue(enumDef.Id).Replace("\r\n", " ").Replace("\r", " ").Replace("\n", " ");
                    result.Append(result.Length == 0 ? "[" : ",");
                    result.AppendFormat("{{\"v\":\"{0}\",\"t\":\"{1}\"", restriction.OptionHtmlId + enumDef.HtmlId, System.Web.HttpUtility.JavaScriptStringEncode(display));
                    //Optional description of the value, shown under the value in the list
                    var description = restriction.GetEnumValueDescription(enumDef);
                    if (!string.IsNullOrEmpty(description)) result.AppendFormat(",\"d\":\"{0}\"", System.Web.HttpUtility.JavaScriptStringEncode(description.Replace("\r\n", " ").Replace("\r", " ").Replace("\n", " ")));
                    result.Append("}");
                }
                result.Append(result.Length == 0 ? "[]" : "]");
            }
            return result.ToString();
        }
    }
}
