//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Seal.Helpers;
using Seal.Model;
using System.Threading;
using System.Collections.Generic;
using System.Globalization;
using System.Collections.Specialized;

namespace SealWebServer.Controllers
{
    /// <summary>
    /// Seal Web Server Controllers Objects
    /// </summary>
    internal class NamespaceDoc
    {
    }

    public partial class HomeController : Controller
    {
        public const string SessionRepository = "SessionRepository";
        public const string SessionLastFolder = "SessionLastFolder";
        public const string SessionUser = "SessionUser";
        public const string SessionNavigationContext = "SessionNavigationContext";
        public const string SessionUploadedFiles = "SessionUploadedFiles";
        public const string SessionAgent = "SessionAgent";
        public const string SessionAgentConfiguration = "SessionAgentConfiguration";


        const string _loginContent = "<html><script>window.top.location.href='Main';</script></html>";
        string _noReportFoundMessage
        {
            get
            {
                return Translate("Sorry, this report is not in your session anymore...");
            }
        }


        Repository Repository
        {
            get
            {
                return getSessionValue(SessionRepository) as Repository;
            }
        }

        /// <summary>
        /// Translate text using the current Repository Locale
        /// </summary>
        [NonAction] // helper, not a routable MVC action (CodeQL: its parameter would be a remote source)
        public string Translate(string reference)
        {
            if (Repository == null) return reference;
            return Repository.TranslateWeb(reference);
        }

        Repository CreateRepository()
        {
            Repository repository = Repository.Create();
            setSessionValue(SessionRepository, repository);
            return repository;
        }

        SecurityUser WebUser
        {
            get
            {
                return getSessionValue(SessionUser) as SecurityUser;
            }
        }

        SecurityUser CreateWebUser()
        {
            if (Repository == null)
            {
                CreateRepository();
            }
            var user = new SecurityUser(Repository.Security);

            setSessionValue(SessionUser, user);
            //Clear previous Session variables
            setSessionValue(SessionNavigationContext, null);
            user.SessionID = SessionKey;
            return user;
        }



        NavigationContext NavigationContext
        {
            get
            {
                NavigationContext result = getSessionValue(SessionNavigationContext) as NavigationContext;
                if (result == null)
                {
                    result = new NavigationContext();
                    setSessionValue(SessionNavigationContext, result);

                }
                return result;
            }
        }

        string getExceptionMessage(Exception ex, bool encodeMessage = false)
        {
            var message = "";
            //User-facing exceptions carry a controlled message (e.g. invalid login), show it even without ShowErrorDetail
            if (ex is LoginException || ex is ValidationException || ex is SessionLostException) message += encodeMessage ? HttpUtility.HtmlEncode(ex.Message) : ex.Message;
            else if (WebUser != null && WebUser.ShowErrorDetail) message += string.Format("{0}<br>{1}<br>{2}", HttpUtility.HtmlEncode(Repository != null ? ex.Message.Replace(Repository.RepositoryPath, "") : ex.Message), HttpUtility.HtmlEncode(RequestUrl), HttpUtility.HtmlEncode(ex.StackTrace));
            else message += "Please consult log files on the server machine to have more information (Logs Repository folder and Windows Event Logs on Windows machine)...";
            return message;
        }

        ContentResult HandleException(Exception ex)
        {
            var detail = getContextDetail(Request, WebUser);
            Audit.LogAudit(AuditType.EventError, WebUser, null, detail, ex.Message);
            WebHelper.WriteWebException(ex, detail);
            var message = "<p style='font-family:Helvetica,Arial,sans-serif;padding-top:60px'><b>Sorry, we got an unexpected exception.</b><br>";
            message += getExceptionMessage(ex, true) + "</p>";
            var content = Content(message);
            content.ContentType = "text/html";
            return content;
        }

        ContentResult _loginContentResult
        {
            get
            {
                var content = Content(_loginContent);
                content.ContentType = "text/html";
                return content;
            }
        }

        bool CheckAuthentication(string sessionId)
        {
            SetSessionId(sessionId);

            if (WebUser == null) CreateWebUser();

            if (!WebUser.IsAuthenticated)
            {
                Authenticate();
                if (WebUser.IsAuthenticated)
                {
                    //New session key after the authentication (session fixation)
                    renewSessionKey();
                    //Load profile (a guest keeps the profile of his session)
                    if (!WebUser.IsGuest) WebUser.LoadProfile();
                    else WebUser.Profile.Path = WebUser.ProfilePath;
                }
            }

            return WebUser.IsAuthenticated;
        }

        /// <summary>
        /// Authentication of an action on a report execution of the session: no user in the session means that the session was lost (expired, server restarted).
        /// The user is then not authenticated again silently (e.g. as Guest when the guests are allowed, the report execution is not in the new session anyway): the caller returns the redirection to the main page.
        /// </summary>
        bool CheckExecutionAuthentication(string sessionId)
        {
            SetSessionId(sessionId);
            if (WebUser == null) return false;
            return CheckAuthentication(sessionId);
        }


        void Authenticate()
        {
            WebUser.WebPrincipal = User;
            WebUser.TrustedBrowserToken = getCookie(SealSecurity.TrustedBrowserCookieName);
            WebUser.Authenticate();
            if (string.IsNullOrEmpty(WebUser.SecurityCode)) WebHelper.WriteLogEntryWeb(WebUser.IsAuthenticated ? EventLogEntryType.SuccessAudit : EventLogEntryType.FailureAudit, WebUser.AuthenticationSummary);
        }

        ContentResult GetContentResult(string filePath)
        {
            Response.Clear();
            Response.Headers.Clear();
            Response.Headers.Append("title", Path.GetFileName(filePath));
            Response.Headers.Append("content-disposition", "inline;filename=\"" + Path.GetFileName(filePath) + "\"");
            Response.ContentType = "text/html";
            return Content(System.IO.File.ReadAllText(filePath));
        }

        /// <summary>
        /// Main entry of the Controller.
        /// No session id is taken from the address: a link could attach the browser to a session chosen by someone else (session fixation).
        /// </summary>
        public ActionResult Main()
        {
            ActionResult result;
            try
            {
                if (Repository == null) CreateRepository();
                var model = new WebMainModel() { Repository = Repository };

                model.ServerPath = WebRootPath;
                model.BaseURL = Request.PathBase.Value;
                model.Request = Request;

                //Init script
                if (!string.IsNullOrEmpty(Repository.Configuration.WebSessionInitScript))
                {
                    RazorHelper.CompileExecute(Repository.Configuration.WebSessionInitScript, model);
                }

                ViewData["AuthenticationConfig"] = AuthenticationConfig;
                result = View(model);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

            return result;
        }

        /// <summary>
        /// Opens an account link of the profile (SealSecurity.AccountLinks): redirects to its url, with a ticket signed for the current user if a secret is set.
        /// The link is given by its index, or by an address 'account' (parameter 'account' of the Web Report Server, see SealSecurity.FindAccountLink).
        /// </summary>
        public ActionResult AccountLink(int index, string account, string sessionId)
        {
            writeDebug("AccountLink");
            try
            {
                SetSessionId(sessionId);
                if (WebUser == null || !WebUser.IsAuthenticated) return RedirectToAction("Main");
                if (account != null) index = WebUser.Security.FindAccountLink(account, WebUser);
                var url = WebUser.Security.GetAccountLinkUrl(index, WebUser);
                if (url == null) return RedirectToAction("Main");
                return Redirect(url);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Logout coming from an accounts portal (its 'Log out'): closes the session of the Web Report Server, then goes back to the address 'account' when it is
        /// the address of a declared account link (SealSecurity.FindAccountLinkAddress, never another site, no ticket), otherwise to the main page.
        /// Uses the session cookie of the browser (top-level navigation): no session id in the address.
        /// </summary>
        public ActionResult AccountLogout(string account)
        {
            writeDebug("AccountLogout");
            try
            {
                if (WebUser != null && (WebUser.IsAuthenticated || WebUser.IsGuest)) logoutWebUser();
                //the session may be new (expired, restart): the repository is not created yet
                var url = (Repository ?? CreateRepository()).Security.FindAccountLinkAddress(account);
                if (url == null) return RedirectToAction("Main");
                return Redirect(url);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Execute a report initiated in a previous execution
        /// </summary>
        public ActionResult ActionExecuteReport(string execution_guid, string sessionId)
        {
            writeDebug("ActionExecuteReport");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;
                if (string.IsNullOrEmpty(execution_guid))
                {
                    //check guid from trigger
                    execution_guid = Request.Form["execution_guid_trigger"];
                    if (string.IsNullOrEmpty(execution_guid)) return new EmptyResult();
                }
                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    Report report = execution.Report;
                    WebHelper.WriteLogEntryWebDetail(EventLogEntryType.Information, string.Format("Starting report '{0}'", report.FilePath), getContextDetail(Request, WebUser));
                    report.IsNavigating = false;
                    report.ExecutionTriggerView = null;
                    initInputRestrictions(report);
                    execution.Execute();
                    return new EmptyResult();
                }
                else throw new Exception(string.Format("No report execution found in session '{0}'", execution_guid));
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Reset the prompted restrictions to their initial values without executing the report, returns the HTML of the restrictions panel
        /// </summary>
        public ActionResult ActionResetRestrictions(string execution_guid, string sessionId)
        {
            writeDebug("ActionResetRestrictions");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;
                var execution = getReportExecution(execution_guid);
                if (execution == null) throw new Exception(string.Format("No report execution found in session '{0}'", execution_guid));

                lock (execution)
                {
                    return Content(execution.ResetPromptedRestrictions());
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Navigate to a new report execution: Either for Drill or SubReport
        /// </summary>
        public ActionResult ActionNavigate(string execution_guid, string navigation_target, string sessionId)
        {
            writeDebug("ActionNavigate");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;
                if (string.IsNullOrEmpty(execution_guid)) return new EmptyResult();

                ReportExecution execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    if (execution.RootReport == null) execution.RootReport = execution.Report;

                    string nav = Request.Form[ReportExecution.HtmlId_navigation_id];
                    if (string.IsNullOrEmpty(nav)) nav = NavigationLink.ReportScriptPrefix;
                    NameValueCollection parameters = null;
                    if (Request.Form.ContainsKey(ReportExecution.HtmlId_navigation_parameters)) parameters = HttpUtility.ParseQueryString(Request.Form[ReportExecution.HtmlId_navigation_parameters]);

                    if (nav.StartsWith(NavigationLink.ReportScriptPrefix)) //Report Script
                    {
                        var data = NavigationContext.NavigateScript(nav, execution.Report, parameters, Request);
                        return Json(data);
                    }
                    else if (nav.StartsWith(NavigationLink.FileDownloadPrefix)) //File download
                    {
                        var filePath = NavigationContext.NavigateScript(nav, execution.Report, parameters, Request);
                        if (!string.IsNullOrEmpty(filePath) && System.IO.File.Exists(filePath))
                        {
                            return getFileResult(filePath, null);
                        }
                        else
                        {
                            throw new Exception(string.Format("Invalid file path got from the navigation script: '{0}'", filePath));
                        }
                    }
                    else if (nav.StartsWith(NavigationLink.ReportExecutionPrefix)) //Report execution
                    {
                        Report report = execution.Report;
                        //The navigation comes from the POST: it must have been issued in the result of the report, the report path must stay within the Reports folder
                        if (!report.IsNavigationAllowed(nav)) throw new Exception("Error: invalid navigation");
                        string path = NavigationContext.GetReportExecutionPath(nav.Substring(3), report.Repository);
                        if (!WebUser.CanExecuteNavigationReport(path)) throw new Exception("Error: no right to execute this report");
                        var newReport = Report.LoadFromFile(path, report.Repository);
                        newReport.WebUrl = report.WebUrl;
                        execution = new ReportExecution() { Report = newReport };
                        report = newReport;
                        setSessionValue(report.ExecutionGUID, execution);

                        WebHelper.WriteLogEntryWebDetail(EventLogEntryType.Information, string.Format("Execute report '{0}'", report.FilePath), getContextDetail(Request, WebUser));

                        report.ExecutionContext = ReportExecutionContext.WebReport;
                        report.SecurityContext = WebUser;
                        report.CurrentViewGUID = report.ViewGUID;

                        report.InitForExecution();
                        execution.RenderHTMLDisplayForViewer();
                        return getFileResult(report.HTMLDisplayFilePath, report);
                    }
                    else
                    {
                        execution = NavigationContext.Navigate(nav, execution, !string.IsNullOrEmpty(navigation_target));
                        Report report = execution.Report;

                        if (string.IsNullOrEmpty(navigation_target))
                        {
                            //Same window, keep the context
                            report.OnlyBody = execution.RootReport.OnlyBody;
                        }
                        else
                        {
                            //Navigation to a new window, simple new execution
                            report.OnlyBody = false;
                            execution.RootReport = null;
                            report.IsNavigating = false;
                        }

                        //Check rights: sub-report folders, report folders or personal folder of the user
                        if (!string.IsNullOrEmpty(Path.GetDirectoryName(report.FilePath)) && !WebUser.CanExecuteNavigationReport(report.FilePath))
                        {
                            throw new Exception(string.Format("Error: no right to execute the report '{0}'", Path.GetFileNameWithoutExtension(report.FilePath)));
                        }

                        setSessionValue(report.ExecutionGUID, execution);

                        WebHelper.WriteLogEntryWebDetail(EventLogEntryType.Information, string.Format("Navigation report '{0}'", report.FilePath), getContextDetail(Request, WebUser));

                        report.ExecutionContext = ReportExecutionContext.WebReport;
                        report.SecurityContext = WebUser;

                        report.InitForExecution();
                        execution.RenderHTMLDisplayForViewer();
                        return getFileResult(report.HTMLDisplayFilePath, report);
                    }
                }
                else
                {
                    throw new Exception(string.Format("No report execution found in session '{0}'", execution_guid));
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Return the current Navigation links for a report execution
        /// </summary>
        public ActionResult ActionGetNavigationLinks(string execution_guid, string sessionId)
        {
            writeDebug("ActionGetNavigationLinks");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                var execution = getReportExecution(execution_guid);
                if (execution != null && execution.RootReport != null)
                {
                    Report report = execution.Report;
                    return Json(new { links = NavigationContext.GetNavigationLinksHTML(execution.RootReport) });
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

            return new EmptyResult();
        }

        /// <summary>
        /// Refresh the report for a report execution
        /// </summary>
        public ActionResult ActionRefreshReport(string execution_guid, string sessionId)
        {
            writeDebug("ActionRefreshReport");
            string error;
            try
            {
                if (!CheckAuthentication(sessionId))
                {
                    error = Helper.ToHtml(_noReportFoundMessage);
                }
                else 
                {
                    var execution = getReportExecution(execution_guid);
                    if (execution != null)
                    {
                        Report report = execution.Report;
                        Debug.WriteLine(string.Format("Report Status {0}", report.Status));
                        if (report.Status == ReportStatus.Executed)
                        {
                            return Json(new { result_ready = true });
                        }
                        else if (report.IsExecuting)
                        {
                            //report is Executing
                            return Json(new
                            {
                                progression = report.ExecutionProgression,
                                progression_message = Helper.ToHtml(report.ExecutionProgressionMessage),
                                progression_models = report.ExecutionProgressionModels,
                                progression_models_message = Helper.ToHtml(report.ExecutionProgressionModelsMessage),
                                progression_tasks = report.ExecutionProgressionTasks,
                                progression_tasks_message = Helper.ToHtml(report.ExecutionProgressionTasksMessage),
                                execution_messages = report.ExecutionView.GetValue("messages_mode") != "disabled" ? Helper.ToHtml(report.ExecutionMessagesToDisplay) : null
                            });
                        }
                        else
                        {
                            return new EmptyResult();
                        }
                    }
                    else
                    {
                        error = Helper.ToHtml(_noReportFoundMessage);
                    }

                }
            }
            catch (Exception ex)
            {
                HandleException(ex);
                error = ex.Message;
            }
            return Json(new { error });
        }

        /// <summary>
        /// Return the Result of a report execution
        /// </summary>
        public ActionResult Result(string execution_guid, string sessionId)
        {
            writeDebug("Result");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;
                if (string.IsNullOrEmpty(execution_guid)) return new EmptyResult();

                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    Report report = execution.Report;
                    NavigationContext.SetNavigation(execution);

                    WebHelper.WriteLogEntryWebDetail(EventLogEntryType.Information, string.Format("Viewing result of report '{0}'", report.FilePath), getContextDetail(Request, WebUser));
                    if (report.HasErrors) WebHelper.WriteLogEntryWebDetail(EventLogEntryType.Error, string.Format("Report '{0}' execution errors:\r\n{1}", report.FilePath, report.ExecutionErrors), getContextDetail(Request, WebUser));
                    string filePath = report.ForOutput || report.HasExternalViewer ? report.HTMLDisplayFilePath : report.ResultFilePath;
                    if (!System.IO.File.Exists(filePath)) throw new Exception("Error: Result file path does not exists...");
                    return getFileResult(filePath, report);
                }
                else throw new Exception(string.Format("No report execution found in session '{0}'", execution_guid));
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }


        /// <summary>
        /// Return the result output of a report execution
        /// </summary>
        public ActionResult OutputResult(string execution_guid, string sessionId)
        {
            writeDebug("OutputResult");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    Report report = execution.Report;
                    return getFileResult(report.ResultFilePath, report);
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

            return Content(_noReportFoundMessage);
        }


        /// <summary>
        /// Cancel a report execution
        /// </summary>
        public ActionResult ActionCancelReport(string execution_guid, string sessionId)
        {
            writeDebug("ActionCancelReport");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    Report report = execution.Report;
                    execution.Report.LogMessage(report.Translate("Cancelling report..."));
                    report.Cancel = true;
                    return new EmptyResult();
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

            return new EmptyResult();
        }

        /// <summary>
        /// Update the value of a view parameter of a report execution
        /// </summary>
        public ActionResult ActionUpdateViewParameter(string execution_guid, string parameter_view_id, string parameter_view_name, string parameter_view_value, bool result_options, string sessionId)
        {
            writeDebug("ActionUpdateViewParameter");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    //Do not allow to change sensible parameters
                    if (parameter_view_name == Parameter.EnableResultsMenuParameter) throw new Exception("Incorrect action");

                    Report report = execution.Report;
                    report.UpdateViewParameter(parameter_view_id, parameter_view_name, parameter_view_value, result_options);

                    //Guide button: remember the state of the guide of this report in the user profile (not saved for a Guest, kept for the session)
                    if (parameter_view_name == "show_guide" && WebUser != null && bool.TryParse(parameter_view_value, out bool showGuide))
                    {
                        if (WebUser.Profile.SetGuideState(report.GUID, showGuide)) WebUser.SaveProfile();
                    }
                    return new EmptyResult();
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

            return Content(_noReportFoundMessage);
        }

        /// <summary>
        /// Return the result of a report execution for a given format
        /// </summary>
        public ActionResult ViewResult(string execution_guid, string format, string sessionId)
        {
            writeDebug("ViewResult");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {

                    if (!execution.Report.ExecutionView.GetBoolValue(Parameter.EnableResultsMenuParameter)) throw new Exception("Invalid operation");
                    ReportFormat f;
                    if (!Enum.TryParse(format, out f)) f = ReportFormat.html;
                    //One generation at a time per execution: the format, the result file path and the errors of the execution are shared,
                    //an export started during another one (e.g. CSV clicked while a long Excel export runs) made the first one save its file with the extension of the second
                    lock (execution)
                    {
                        //No export during the execution: the models are not complete, and the execution generates its own result with the same format and file path
                        if (execution.Report.IsExecuting) throw new ValidationException(Translate("The report is being executed"));

                        var start = DateTime.Now;
                        var errorsBefore = execution.Report.ExecutionErrors ?? "";
                        var fileResult = execution.GenerateResult(f);
                        //Errors of the generation (e.g. the browser converting in PDF did not start): the result is then an error page, the export is audited with the error and logged
                        var errors = execution.Report.ExecutionErrors ?? "";
                        var newErrors = errors.Length > errorsBefore.Length && errors.StartsWith(errorsBefore) ? errors.Substring(errorsBefore.Length).Trim() : "";
                        if (!string.IsNullOrEmpty(newErrors)) WebHelper.WriteWebException(new Exception(newErrors), getContextDetail(Request, WebUser));
                        Audit.LogReportExportAudit(execution.Report, f, Convert.ToInt32((DateTime.Now - start).TotalSeconds), newErrors);
                        return getFileResult(fileResult, execution.Report);
                    }
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

            return Content(_noReportFoundMessage);
        }

        const string SessionFeedbackDates = "SessionFeedbackDates";
        /// <summary>
        /// Maximum number of feedbacks sent per session and per hour
        /// </summary>
        public const int MaxFeedbacksPerHour = 10;

        /// <summary>
        /// Send a feedback on the result of a report execution (guests included): the context is taken from the execution, the 'Feedback Script' of the security processes it.
        /// The field 'website' is a trap for robots (hidden in the form): if it has a value, the feedback is ignored and accepted.
        /// Returns { ok, message }.
        /// </summary>
        public ActionResult ActionSendFeedback(string execution_guid, string kind, string text, string expected_value, string source_url, string email, int rating,
            string viewid, string target_label, string target_value, string row_label, string website, string sessionId)
        {
            writeDebug("ActionSendFeedback");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;
                var configuration = Repository.Configuration;
                if (!configuration.FeedbackEnabled) throw new Exception("Invalid operation");

                var execution = getReportExecution(execution_guid);
                if (execution == null) return Json(new { ok = false, message = _noReportFoundMessage });

                var thanks = Translate("Thank you for your feedback.");
                if (!string.IsNullOrEmpty(website)) return Json(new { ok = true, message = thanks }); //robot

                //Limit per session
                var dates = getSessionValue(SessionFeedbackDates) as List<DateTime> ?? new List<DateTime>();
                dates.RemoveAll(i => i < DateTime.Now.AddHours(-1));
                if (dates.Count >= MaxFeedbacksPerHour) return Json(new { ok = false, message = Translate("You have sent too many feedbacks, please try again later.") });

                var feedback = new ReportFeedback()
                {
                    User = WebUser,
                    Text = text,
                    ExpectedValue = expected_value,
                    SourceUrl = source_url,
                    Email = email,
                    Rating = rating,
                    ViewId = viewid,
                    TargetLabel = target_label,
                    TargetValue = target_value,
                    RowLabel = row_label,
                    Culture = Repository.CultureInfo?.Name,
                    ClientAddress = Request.HttpContext.Connection.RemoteIpAddress?.ToString(),
                    ClientApplication = Request.Headers.UserAgent.ToString()
                };
                if (Enum.TryParse(kind, out ReportFeedbackKind feedbackKind) && Enum.IsDefined(typeof(ReportFeedbackKind), feedbackKind)) feedback.Kind = feedbackKind;
                feedback.Normalize();
                if (!feedback.HasContent) return Json(new { ok = false, message = Translate("Please describe your feedback.") });

                lock (execution)
                {
                    feedback.SetReportContext(execution.Report);
                }
                var refusal = configuration.ProcessFeedback(feedback);
                if (refusal != null) return Json(new { ok = false, message = refusal });

                dates.Add(DateTime.Now);
                setSessionValue(SessionFeedbackDates, dates);
                return Json(new { ok = true, message = string.IsNullOrEmpty(feedback.Reply) ? thanks : feedback.Reply });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Return the Html result of a report execution as a file
        /// </summary>
        public ActionResult HtmlResultFile(string execution_guid, string sessionId)
        {
            writeDebug("HtmlResultFile");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    return getFileResult(execution.Report.ResultFilePath, execution.Report);
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

            return Content(_noReportFoundMessage);
        }

        /// <summary>
        /// Return the table data of a Page (for DataTables server Pagination)
        /// </summary>
        public ActionResult ActionGetTableData(string execution_guid, string viewid, string pageid, string parameters, string sessionId)
        {
            writeDebug("ActionGetTableData");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                ReportExecution execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    var view = execution.Report.ExecutionView.GetView(viewid);
                    if (view != null && view.ModelView != null)
                    {
                        var page = view.ModelView.Model.Pages.FirstOrDefault(i => i.PageId == pageid);
                        if (page == null && view.ModelView.Model.Pages.Count > 0) page = view.ModelView.Model.Pages.First();
                        if (page != null)
                        {
                            return Json(page.DataTable.GetLoadTableData(view, parameters));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

            return Content(_noReportFoundMessage);
        }

        /// <summary>
        /// Update values chosen for an Enum in a report execution
        /// </summary>
        public ActionResult ActionUpdateEnumValues(string execution_guid, string id, string values, string sessionId)
        {
            writeDebug("ActionUpdateEnumValues");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    execution.UpdateEnumValues(id, values);
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
            return Json(new { });
        }

        /// <summary>
        /// Return the list of values for a Enumerated list with a filter for a report execution
        /// </summary>
        public ActionResult ActionGetEnumValues(string execution_guid, string enum_id, string filter, string sessionId)
        {
            writeDebug("ActionGetEnumValues");
            string result = "";
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                var execution = getReportExecution(execution_guid);
                if (execution != null)
                {
                    result = execution.GetEnumValues(enum_id, filter);
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
            return Json(result);
        }


        void parseViews(ReportView view, List<string> views)
        {
            views.Add(view.Parse());
            foreach (var child in view.Views)
            {
                parseViews(child, views);
            }
        }

        /// <summary>
        /// Execute a report and parse the views involved when triggered from a Restrictions View
        /// </summary>
        public ActionResult ActionExecuteFromTrigger(string execution_guid, string form_id, string sessionId)
        {
            writeDebug("ActionExecuteFromTrigger");
            var views = new List<string>();
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                ReportExecution execution = getReportExecution(execution_guid);
                if (execution == null) throw new Exception(string.Format("Unable to find execution id {0}", execution_guid));

                var report = execution.Report;
                report.ExecutionTriggerView = execution.Report.AllViews.FirstOrDefault(i => form_id.EndsWith(i.IdSuffix));

                if (!string.IsNullOrEmpty(form_id) && execution != null)
                {
                    lock (execution)
                    {
                        report.IsNavigating = false;
                        initInputRestrictions(report);

                        //Get all restrictions involved
                        bool hasInputValue = false;
                        foreach (ReportRestriction restriction in report.ExecutionInputValues.Where(i => i.Prompt != PromptType.None || i.AllowAPI))
                        {
                            if (!string.IsNullOrEmpty(report.GetInputRestriction(restriction.OperatorHtmlId)))
                            {
                                hasInputValue = true;
                                break;
                            }
                        }

                        var restrictions = new List<string>();
                        foreach (ReportModel model in report.ExecutionModels)
                        {
                            foreach (ReportRestriction restriction in
                                model.ExecutionRestrictions.Where(i => i.Prompt != PromptType.None || i.AllowAPI)
                                .Union(model.ExecutionAggregateRestrictions.Where(i => i.Prompt != PromptType.None || i.AllowAPI))
                                .Union(model.ExecutionCommonRestrictions.Where(i => i.Prompt != PromptType.None || i.AllowAPI))
                                )
                            {
                                if (!string.IsNullOrEmpty(report.GetInputRestriction(restriction.OperatorHtmlId)))
                                {
                                    restrictions.Add(restriction.GUID);
                                }
                            }
                        }

                        //Execute the report
                        report.IsNavigating = false;
                        execution.Execute();
                        while (report.IsExecuting && !report.Cancel) Thread.Sleep(100);

                        foreach (var view in execution.Report.AllViews.Where(i => i.Model != null || i.RestrictionsGUID.Count > 0 || i.GetBoolValue(Parameter.ForceRefreshParameter)))
                        {
                            bool parseView = hasInputValue; //Parse all if input value involved
                            if (!parseView) parseView = view.GetBoolValue(Parameter.ForceRefreshParameter);

                            if (!parseView && view.Model != null) //Parse if one restriction in the model
                            {
                                parseView = view.Model.AllExecutionRestrictions.Exists(i => restrictions.Contains(i.GUID));
                            }

                            if (!parseView && view.RestrictionsGUID != null) //Parse restriction views having the restriction                            
                            {
                                parseView = view.RestrictionsGUID.Exists(i => restrictions.Contains(i));
                            }

                            if (parseView)
                            {
                                try
                                {
                                    report.Status = ReportStatus.RenderingDisplay;
                                    report.CurrentModelView = view;
                                    views.Add(view.Parse());
                                }
                                finally
                                {
                                    report.Status = ReportStatus.Executed;
                                }
                            }
                        }

                        //parse information and messages...
                        try
                        {
                            var key = report.ExecutionView.GetPartialTemplateKey("Report.iInformation", report.ExecutionView);
                            views.Add(RazorHelper.CompileExecute(report.ExecutionView.Template.GetPartialTemplateText("Report.iInformation"), report.ExecutionView, key));
                            key = report.ExecutionView.GetPartialTemplateKey("Report.iMessages", report.ExecutionView);
                            views.Add(RazorHelper.CompileExecute(report.ExecutionView.Template.GetPartialTemplateText("Report.iMessages"), report.ExecutionView, key));
                        }
                        finally
                        {
                            report.Status = ReportStatus.Executed;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
            return Json(views);
        }

        /// <summary>
        /// Execute a report in a new window when triggered from a Restrictions View
        /// </summary>
        public ActionResult ActionExecuteFromTriggerNewWindow(string execution_guid_trigger, string form_id, string sessionId)
        {
            writeDebug("ActionExecuteFromTriggerNewWindow");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;

                ReportExecution execution = getReportExecution(execution_guid_trigger);
                if (execution == null) throw new Exception(string.Format("Unable to find execution id {0}", execution_guid_trigger));

                var report = execution.Report;
                report.ExecutionTriggerView = execution.Report.AllViews.FirstOrDefault(i => form_id.EndsWith(i.IdSuffix));
                //Trigger in another window
                var rootReport = execution.RootReport;
                var triggerViewGUID = report.ExecutionTriggerView.GUID;
                report.IsNavigating = false;
                report.PreInputRestrictions.Clear();
                //Reapply restrictions
                initInputRestrictions(report);
                //Apply input restrictions if any
                if (report.InputRestrictions.Count > 0) execution.CheckInputRestrictions();

                //Reset context for navigation, remove previous, keep root
                var keys = NavigationContext.Navigations.Where(i => i.Value.Execution.RootReport.ExecutionGUID == report.ExecutionGUID).ToArray();
                foreach (var key in keys) NavigationContext.Navigations.Remove(key.Key);

                //Clone the report for a new execution
                report = report.Clone(); //New executionGUID
                report.ExecutionTriggerView = execution.Report.AllViews.FirstOrDefault(i => i.GUID == triggerViewGUID);
                //Set execution view
                if (report.ExecutionTriggerView != null) report.CurrentViewGUID = string.IsNullOrEmpty(report.ExecutionTriggerView.GetValue(Parameter.RestrictionsExecView)) ? report.ViewGUID : report.ExecutionTriggerView.GetValue(Parameter.RestrictionsExecView);

                execution = initReportExecution(report, report.CurrentViewGUID, "", false);
                report.IsNavigating = false;
                execution.Execute();
                while (report.IsExecuting && !report.Cancel) Thread.Sleep(100);

                //Set navigation context
                NavigationContext.SetNavigation(execution);

                return getFileResult(report.HTMLDisplayFilePath, report);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }


        #region private methods

        void checkSWIAuthentication()
        {
            if (WebUser == null || !WebUser.IsAuthenticated) throw new SessionLostException("Error: user is not authenticated");
        }

        JsonResult HandleSWIException(Exception ex)
        {
            JsonResult result = null;
            try
            {
                if (!(ex is ValidationException) && !(ex is SessionLostException))
                {
                    var detail = getContextDetail(Request, WebUser);
                    Audit.LogAudit(ex is LoginException ? AuditType.LoginFailure : AuditType.EventError, WebUser, null, detail, ex.Message);
                    WebHelper.WriteWebException(ex, detail);
                }
                result = Json(new { error = getExceptionMessage(ex), authenticated = (WebUser != null && WebUser.IsAuthenticated) });
            }
            catch (Exception ex2)
            {
                if (ex != null) Helper.WriteLogException("HandleSWIException1", ex);
                Helper.WriteLogException("HandleSWIException2", ex2);
                result = Json(new { error = getExceptionMessage(ex2) + (ex != null ? getExceptionMessage(ex) : "") });
            }
            return result;
        }

        string getFullPath(string path)
        {
            return WebUser.GetFullPath(path);
        }

        SWIFolder getParentFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new Exception("Error: path must be supplied");
            if (path.Contains("..\\") || path.Contains("../")) throw new Exception("Error: invalid path");
            path = FileHelper.ConvertOSFilePath(path);
            return getFolder(SWIFolder.GetParentPath(path));
        }
        SWIFolder getFolder(string path)
        {
            checkSWIAuthentication();
            return WebUser.GetFolder(path);
        }

        SWIFolderDetail getFolderDetail(string path, bool refresh = false)
        {
            path = FileHelper.ConvertOSFilePath(path);
            if (string.IsNullOrEmpty(path)) throw new Exception("Error: path must be supplied");

            SWIFolderDetail folderDetail = null;
            if (refresh)
            {
                WebUser.FolderDetails.RemoveAll(i => i.folder.path == path);
            }
            else
            {
                folderDetail = WebUser.FolderDetails.FirstOrDefault(i => i.folder.path == path);
                if (folderDetail != null)
                {
                    return folderDetail;
                }
            }

            SWIFolder folder = getFolder(path);
            var files = new List<SWIFile>();
            if (folder.right > 0)
            {
                //Reports scheduled by the user with a web schedule (not defined in the report file)
                var webScheduledPaths = WebUser.CanUseWebSchedules ? new HashSet<string>(getUserWebSchedules().Select(i => i.WebPath), StringComparer.OrdinalIgnoreCase) : new HashSet<string>();
                //The folder may have been deleted since the tree was built (e.g. by a task or a script): no file instead of an exception
                var fullPath = folder.GetFullPath();
                foreach (string newPath in Directory.Exists(fullPath) ? Directory.GetFiles(fullPath, "*.*") : Array.Empty<string>())
                {
                    //Repository folders list report and shortcut files as plain files (download/manage only, no execution through a repository path)
                    bool isReport = !folder.IsRepository && FileHelper.IsReportFile(newPath);
                    //check right on files only
                    if (folder.files && isReport) continue;
                    if (folder.IsPersonal && newPath.ToLower() == WebUser.ProfilePath.ToLower()) continue;

                    var file = new SWIFile()
                    {
                        path = FileHelper.ConvertOSFilePath(folder.Combine(Path.GetFileName(newPath))),
                        name = Repository.TranslateFileName(newPath) + (isReport ? "" : Path.GetExtension(newPath)),
                        last = System.IO.File.GetLastWriteTime(newPath).ToString("G", Repository.CultureInfo),
                        isreport = isReport,
                        right = folder.right,
                        reportdownload = isReport && folder.reportdownload
                    };
                    if (!folder.IsRepository && FileHelper.IsShortcutFile(newPath))
                    {
                        fillShortcut(folder, newPath, file);
                        //a files only folder does not list shortcuts resolving to a report
                        if (folder.files && file.isreport) continue;
                    }
                    if (file.isreport)
                    {
                        //Lightweight scan of the report file to flag Task reports and scheduled reports in the listing
                        var listingInfo = Report.GetListingInfo(file.targetpath != null ? getFullPath(file.targetpath) : newPath);
                        file.istask = listingInfo.IsTask;
                        file.isscheduled = listingInfo.HasSchedule;
                        //Same rule as SWIGetReportDetail: with only the main view, the panel would bring nothing more than the execution
                        file.showoutputs = listingInfo.HasViewOrOutputChoice((FolderRight)file.right >= FolderRight.ExecuteReportOuput, WebUser.Name);
                        if (webScheduledPaths.Contains(file.targetpath ?? file.path)) file.isscheduled = true;
                        //Same rules as SWIGetReportDetail: right 'Edit schedules' to create a web schedule, right 'Edit' for the schedules defined in the report (the right of a shortcut is the most restrictive of both folders)
                        file.showschedules = !file.broken && ((WebUser.CanUseWebSchedules && (FolderRight)file.right >= FolderRight.Schedule) || (file.isscheduled && canEditReportSchedules(folder, file.right)));
                    }
                    file.isfavorite = WebUser.Profile.Favorites.Exists(i => i.Path == (file.targetpath ?? file.path));
                    files.Add(file);
                }
            }

            //Folder Detail script
            WebUser.FolderDetail = new SWIFolderDetail() { folder = folder, files = files };
            WebUser.ScriptNumber = 1;
            foreach (var group in WebUser.SecurityGroups.Where(i => !string.IsNullOrEmpty(i.FolderDetailScript)).OrderBy(i => i.Name))
            {
                RazorHelper.CompileExecute(group.FolderDetailScript, WebUser);
                WebUser.ScriptNumber++;
            }
            folderDetail = WebUser.FolderDetail;
            WebUser.FolderDetails.Add(folderDetail);

            return folderDetail;
        }

        SWIFile getFileDetail(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new Exception("Error: path must be supplied");
            path = FileHelper.ConvertOSFilePath(path);
            var folderDetail = getFolderDetail(SWIFolder.GetParentPath(path));
            var fileDetail = folderDetail.files.FirstOrDefault(i => i.path == path);
            if (fileDetail == null)
            {
                folderDetail = getFolderDetail(SWIFolder.GetParentPath(path), true);
                fileDetail = folderDetail.files.FirstOrDefault(i => i.path == path);
            }
            if (fileDetail == null)
            {
                throw new Exception("Error: file not found");
            }
            return fileDetail;
        }

        /// <summary>
        /// Resolves a shortcut file (.srln) to its target repository path.
        /// Sets effectiveRight to min(shortcut folder right, target folder right).
        /// Throws if the shortcut is broken, points to another shortcut, or the user has no right on either side.
        /// </summary>
        string resolveShortcut(string path, out int effectiveRight)
        {
            path = FileHelper.ConvertOSFilePath(path);

            SWIFolder shortcutFolder = getParentFolder(path);
            if (shortcutFolder.right == 0) throw new Exception("Error: no right on this folder");

            string shortcutFullPath = getFullPath(path);
            if (!System.IO.File.Exists(shortcutFullPath)) throw new Exception("Error: shortcut not found");

            var shortcut = ReportShortcut.LoadFromFile(shortcutFullPath);
            string targetPath = string.IsNullOrEmpty(shortcut.TargetPath) ? "" : FileHelper.ConvertOSFilePath(shortcut.TargetPath);
            if (string.IsNullOrEmpty(targetPath)) throw new Exception("Error: the shortcut has no target");
            if (FileHelper.IsShortcutFile(targetPath)) throw new Exception("Error: a shortcut cannot reference another shortcut");

            SWIFolder targetFolder = getFolder(SWIFolder.GetParentPath(targetPath));
            if (targetFolder.right == 0) throw new Exception("Error: no right on the shortcut target");

            if (!FileHelper.ExistsWithExactName(getFullPath(targetPath))) throw new Exception("Error: the shortcut target cannot be found");

            effectiveRight = Math.Min(shortcutFolder.right, targetFolder.right);
            return targetPath;
        }

        /// <summary>
        /// Fills a SWIFile representing a shortcut (.srln) with the resolved target metadata for display.
        /// Does not throw: a shortcut that cannot be resolved is flagged as broken.
        /// </summary>
        void fillShortcut(SWIFolder folder, string shortcutFullPath, SWIFile file)
        {
            file.isshortcut = true;
            var resolved = false;
            try
            {
                var shortcut = ReportShortcut.LoadFromFile(shortcutFullPath);
                string targetPath = string.IsNullOrEmpty(shortcut.TargetPath) ? "" : FileHelper.ConvertOSFilePath(shortcut.TargetPath);
                if (!string.IsNullOrEmpty(targetPath) && !FileHelper.IsShortcutFile(targetPath))
                {
                    SWIFolder targetFolder = getFolder(SWIFolder.GetParentPath(targetPath));
                    string targetFullPath = getFullPath(targetPath);
                    if (targetFolder.right != 0 && FileHelper.ExistsWithExactName(targetFullPath))
                    {
                        file.targetpath = targetPath;
                        file.isreport = FileHelper.IsReportFile(targetPath);
                        file.right = Math.Min(folder.right, targetFolder.right);
                        //The definition lives in the target folder: like the rights, the most restrictive download setting of both folders applies
                        file.reportdownload = file.isreport && folder.reportdownload && targetFolder.reportdownload;
                        file.name = !string.IsNullOrEmpty(shortcut.Name) ? shortcut.Name : Repository.TranslateFileName(targetFullPath) + (file.isreport ? "" : Path.GetExtension(targetFullPath));
                        resolved = true;
                    }
                }
            }
            catch
            {
                //Unexpected error (e.g. invalid shortcut file): flag as broken below
            }

            if (!resolved)
            {
                file.broken = true;
                file.isreport = false;
                file.reportdownload = false;
                file.right = folder.right;
            }
        }

        void fillFolder(SWIFolder folder)
        {
            WebUser.FillFolder(folder);
        }

        void searchFolder(SWIFolder folder, string pattern, List<SWIFile> files)
        {
            var folderDetail = getFolderDetail(folder.path, true);
            if (pattern == null) pattern = "";

            foreach (var file in (folderDetail.files.Where(i => i.name.ToLower().Contains(pattern.ToLower()))))
            {
                files.Add(new SWIFile()
                {
                    path = file.path,
                    name = folder.fullname + (folder.fullname.EndsWith(Path.DirectorySeparatorChar.ToString()) ? "" : Path.DirectorySeparatorChar.ToString()) + file.name,
                    last = file.last,
                    isreport = file.isreport,
                    isfavorite = file.isfavorite,
                    isshortcut = file.isshortcut,
                    targetpath = file.targetpath,
                    broken = file.broken,
                    istask = file.istask,
                    isscheduled = file.isscheduled,
                    showschedules = file.showschedules,
                    showoutputs = file.showoutputs,
                    right = file.right,
                    reportdownload = file.reportdownload
                });

            }

            foreach (string subFolder in Directory.GetDirectories(folder.GetFullPath()))
            {
                // _Agents and _Schedules are hidden system folders – skip them during searches too
                if (folder.IsPersonal && Repository.IsPersonalSystemFolder(Path.GetFileName(subFolder))) continue;

                SWIFolder sub = getFolder(folder.Combine(subFolder));
                if (sub.right > 0) searchFolder(sub, pattern, files);
            }
        }

        void initInputRestrictions(Report report)
        {
            report.InputRestrictions.Clear();

            //Do not use input restrictions for navigation...
            if (report.IsNavigating) return;

            if (report.PreInputRestrictions.Count > 0)
            {
                int i = 0;
                while (true)
                {
                    string prefix = string.Format("r{0}", i);
                    string key = prefix + "_name";
                    if (report.PreInputRestrictions.ContainsKey(key))
                    {
                        var displayName = report.PreInputRestrictions[key].ToLower();
                        foreach (ReportRestriction restriction in report.ExecutionCommonRestrictions.Where(j => j.DisplayNameEl.ToLower() == displayName))
                        {
                            //Convert values to normal input using the html id...
                            key = prefix + "_operator";
                            if (report.PreInputRestrictions.ContainsKey(key))
                            {
                                //operator
                                report.InputRestrictions.Add(restriction.OperatorHtmlId, report.PreInputRestrictions[key]);
                                if (restriction.IsEnumRE)
                                {
                                    restriction.SetEnumHtmlIds();

                                    //options
                                    key = prefix + "_enum_values";
                                    if (report.PreInputRestrictions.ContainsKey(key))
                                    {
                                        var optionValues = report.PreInputRestrictions[key];
                                        //Convert values into index of the enum...
                                        var preOptionvalues = optionValues.Split(',');
                                        foreach (var enumDef in restriction.MetaEnumValuesRE)
                                        {
                                            if (preOptionvalues.Contains(enumDef.Id))
                                            {
                                                report.InputRestrictions.Add(restriction.OptionHtmlId + enumDef.HtmlId, "true");
                                            }
                                        }
                                    }
                                }
                                else if (restriction.IsDateTime)
                                {
                                    //convert to user input format
                                    DateTime dt;
                                    key = prefix + "_value_1";
                                    if (report.PreInputRestrictions.ContainsKey(key))
                                    {
                                        if (DateTime.TryParseExact(report.PreInputRestrictions[key], "yyyyMMdd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                                        {
                                            report.InputRestrictions.Add(restriction.ValueHtmlId + "_1", ((IFormattable)dt).ToString(report.ExecutionView.CultureInfo.DateTimeFormat.ShortDatePattern, report.ExecutionView.CultureInfo));
                                        }
                                    }
                                    key = prefix + "_value_2";
                                    if (report.PreInputRestrictions.ContainsKey(key))
                                    {
                                        if (DateTime.TryParseExact(report.PreInputRestrictions[key], "yyyyMMdd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                                        {
                                            report.InputRestrictions.Add(restriction.ValueHtmlId + "_2", ((IFormattable)dt).ToString(report.ExecutionView.CultureInfo.DateTimeFormat.ShortDatePattern, report.ExecutionView.CultureInfo));
                                        }
                                    }
                                    key = prefix + "_value_3";
                                    if (report.PreInputRestrictions.ContainsKey(key))
                                    {
                                        if (DateTime.TryParseExact(report.PreInputRestrictions[key], "yyyyMMdd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                                        {
                                            report.InputRestrictions.Add(restriction.ValueHtmlId + "_3", ((IFormattable)dt).ToString(report.ExecutionView.CultureInfo.DateTimeFormat.ShortDatePattern, report.ExecutionView.CultureInfo));
                                        }
                                    }
                                    key = prefix + "_value_4";
                                    if (report.PreInputRestrictions.ContainsKey(key))
                                    {
                                        if (DateTime.TryParseExact(report.PreInputRestrictions[key], "yyyyMMdd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                                        {
                                            report.InputRestrictions.Add(restriction.ValueHtmlId + "_4", ((IFormattable)dt).ToString(report.ExecutionView.CultureInfo.DateTimeFormat.ShortDatePattern, report.ExecutionView.CultureInfo));
                                        }
                                    }

                                }
                                else
                                {
                                    //standard values
                                    key = prefix + "_value_1";
                                    if (report.PreInputRestrictions.ContainsKey(key)) report.InputRestrictions.Add(restriction.ValueHtmlId + "_1", report.PreInputRestrictions[key]);
                                    key = prefix + "_value_2";
                                    if (report.PreInputRestrictions.ContainsKey(key)) report.InputRestrictions.Add(restriction.ValueHtmlId + "_2", report.PreInputRestrictions[key]);
                                    key = prefix + "_value_3";
                                    if (report.PreInputRestrictions.ContainsKey(key)) report.InputRestrictions.Add(restriction.ValueHtmlId + "_3", report.PreInputRestrictions[key]);
                                    key = prefix + "_value_4";
                                    if (report.PreInputRestrictions.ContainsKey(key)) report.InputRestrictions.Add(restriction.ValueHtmlId + "_4", report.PreInputRestrictions[key]);
                                }
                            }
                        }
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
            else
            {
                //get restriction values from the form request (if any)
                foreach (string key in Request.Form.Keys)
                {
                    string value = Request.Form[key];
                    if (value != null)
                    {
                        if (key.EndsWith("_Option_Value"))
                        {
                            foreach (string optionValue in value.Split(','))
                            {
                                report.InputRestrictions.Add(optionValue, "true");
                            }
                        }
                        else
                        {
                            report.InputRestrictions.Add(key, value);
                        }
                    }
                }
            }
            report.PreInputRestrictions.Clear();
        }


        private ReportExecution initReportExecution(Report report, string viewGUID, string outputGUID, bool toResult)
        {
            Repository repository = report.Repository;

            report.ExecutionContext = toResult ? ReportExecutionContext.WebOutput : ReportExecutionContext.WebReport;
            report.SecurityContext = WebUser;
            report.CurrentViewGUID = report.ViewGUID;

            //set connections
            foreach (var source in report.Sources)
            {
                var connection = WebUser.Profile.Connections.FirstOrDefault(i => i.SourceGUID == source.MetaSourceGUID && i.ConnectionGUID != ReportSource.DefaultRepositoryConnectionGUID);
                if (connection != null) source.ConnectionGUID = connection.ConnectionGUID;
            }

            //Init Pre Input restrictions
            report.PreInputRestrictions.Clear();
            foreach (string key in Request.Form.Keys) report.PreInputRestrictions.Add(key, Request.Form[key]);
            foreach (string key in Request.Query.Keys) report.PreInputRestrictions.Add(key, Request.Query[key]);

            //execute to output
            if (!string.IsNullOrEmpty(outputGUID))
            {
                report.OutputToExecute = report.Outputs.FirstOrDefault(i => i.GUID == outputGUID);
                if (report.OutputToExecute == null) throw new Exception("Invalid report output to execute");
                if (!report.OutputToExecute.PublicExec && !string.IsNullOrEmpty(report.OutputToExecute.UserName) && WebUser.Name != report.OutputToExecute.UserName) throw new Exception("This output is not public and can only be executed by:" + report.OutputToExecute.UserName);
                report.ExecutionContext = ReportExecutionContext.WebOutput;
                report.CurrentViewGUID = report.OutputToExecute.ViewGUID;
            }

            //execute with custom view
            if (!string.IsNullOrEmpty(viewGUID)) report.CurrentViewGUID = viewGUID;

            ReportExecution execution = new ReportExecution() { Report = report };

            setSessionValue(report.ExecutionGUID, execution);
            report.WebUrl = GetWebUrl(Request, Response);
            report.ForceShowErrorMessages = WebUser.ShowErrorDetail;

            //Purge temp files here
            FileHelper.PurgeTempApplicationDirectory();

            report.InitForExecution();
            initInputRestrictions(report);
            //Apply input restrictions if any
            if (report.InputRestrictions.Count > 0) execution.CheckInputRestrictions();

            return execution;
        }

        private ReportExecution getReportExecution(string execution_guid)
        {
            ReportExecution result = null;
            if (!string.IsNullOrEmpty(execution_guid) && getSessionValue(execution_guid) is ReportExecution)
            {
                result = getSessionValue(execution_guid) as ReportExecution;
            }
            return result;
        }

        #endregion
    }
}
