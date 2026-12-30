//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Seal.Helpers;
using Seal.Model;
using System.Threading;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.IdentityModel.Tokens.Jwt;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using System.Web;
using Seal.AI;

namespace SealWebServer.Controllers
{
    /// <summary>
    /// Main Controller of the Web Report Server
    /// </summary>
    public partial class HomeController : Controller, ReportExecutionLog
    {
        // ── AI cancellation support ──────────────────────────────────────────
        private class CancellationFlagOperation : ICancelOperation
        {
            private volatile bool _cancel;
            public bool Cancel => _cancel;
            public void RequestCancel() => _cancel = true;
        }

        private static readonly ConcurrentDictionary<string, CancellationFlagOperation> _aiCancelTokens
            = new ConcurrentDictionary<string, CancellationFlagOperation>();

        // Per-session queue of progress ("thinking") steps emitted by AIAgent.Chat while it runs.
        // SWIGetAIAgentResponse fills it; SWIGetAIAgentProgress drains it as the chat panel polls.
        private static readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _aiProgress
            = new ConcurrentDictionary<string, ConcurrentQueue<string>>();
        // ────────────────────────────────────────────────────────────────────
        [Authorize]
        public async Task<IActionResult> Login(string returnUrl)
        {
            var idToken = await HttpContext.GetTokenAsync(OpenIdConnectParameterNames.IdToken);

            // Validating the token expiration
            try
            {
                SetWebUser(default, default, idToken);
                //Single sign-on: strong login for the OAuth authorization of the MCP server
                WebUser.StrongAuthentication = true;
            }
            catch (Exception ex)
            {

                return HandleSWIException(ex);
            }

            //Back to a local page only (e.g. the consent page of the MCP server)
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
            return RedirectToAction("Main");
        }

        private void SetWebUser(string user, string password, string token)
        {
            CreateWebUser();
            WebUser.WebPrincipal = User;
            WebUser.WebUserName = user;
            WebUser.WebPassword = password;
            WebUser.Token = token;
            WebUser.Request = Request;
            WebUser.WebHostName = Request.Host.Host;
            Authenticate();

            if (WebUser.SecurityGroups.Count == 0) throw new LoginException(string.IsNullOrEmpty(WebUser.Error) ? Translate("Invalid user name or password") : WebUser.Error);
            //New session key after the authentication: a key known before the login cannot be used afterwards (session fixation)
            renewSessionKey();
            //Load profile (a guest keeps the profile of his session)
            if (!WebUser.IsGuest) WebUser.LoadProfile();
            else WebUser.Profile.Path = WebUser.ProfilePath;
            checkRecentFiles();
        }

        private object getNotAuthenticatedProfile()
        {
            //The session may be new (expired, application restart, session cookie replaced): the repository is not created yet
            var repository = Repository ?? CreateRepository();
            return new
            {
                authenticated = false,
                showresetpassword = repository.Security.ResetPasswordActive
            };
        }


        private SWIUserProfile getUserProfile()
        {
            //Set repository defaults
            var defaultGroup = WebUser.DefaultGroup;
            if (!string.IsNullOrEmpty(defaultGroup.LogoName)) Repository.Configuration.LogoName = defaultGroup.LogoName;

            string culture = WebUser.Profile.Culture;
            if (!string.IsNullOrEmpty(culture)) Repository.SetCultureInfo(culture);
            else if (!string.IsNullOrEmpty(defaultGroup.Culture)) Repository.SetCultureInfo(defaultGroup.Culture);
            else Repository.ResetCultureInfo();

            string reportToExecute = "", reportToExecuteName = "";
            bool executeLast = false;
            if (defaultGroup.EditProfile && WebUser.Profile.OnStartup != StartupOptions.Default)
            {
                if (WebUser.Profile.OnStartup == StartupOptions.ExecuteLast && WebUser.Profile.RecentReports.Count > 0) executeLast = true;
                else if (WebUser.Profile.OnStartup == StartupOptions.ExecuteReport)
                {
                    reportToExecute = WebUser.Profile.StartUpReport;
                    //The name is optional: name of the report by default, as for the startup report of the group
                    reportToExecuteName = string.IsNullOrEmpty(WebUser.Profile.StartupReportName) ? Repository.TranslateFileName(reportToExecute ?? "") : WebUser.Profile.StartupReportName;
                }
            }
            else
            {
                if (defaultGroup.OnStartup == StartupOptions.ExecuteLast) executeLast = true;
                else if (defaultGroup.OnStartup == StartupOptions.ExecuteReport)
                {
                    reportToExecute = defaultGroup.StartupReport;
                    reportToExecuteName = string.IsNullOrEmpty(defaultGroup.StartupReportName) ? Repository.TranslateFileName(defaultGroup.StartupReport) : Repository.TranslateReportDisplayName(defaultGroup.StartupReport, defaultGroup.StartupReportName);
                }
            }

            if (executeLast && WebUser.Profile.RecentReports.Count > 0)
            {
                reportToExecute = WebUser.Profile.RecentReports[0].Path;
                reportToExecuteName = WebUser.Profile.RecentReports[0].Name;
            }

            var profile = new SWIUserProfile()
            {
                name = WebUser.Name,
                group = WebUser.SecurityGroupsDisplay,
                culture = culture,
                language = Repository.CultureInfo.TwoLetterISOLanguageName,
                folder = WebUser.Profile.LastFolder,
                showfolders = WebUser.ShowFoldersView,
                editprofile = WebUser.EditProfile,
                editconnections = WebUser.EditConnections,
                usertag = WebUser.Tag,
                onstartup = WebUser.Profile.OnStartup,
                startupreport = WebUser.Profile.StartUpReport,
                startupreportname = WebUser.Profile.StartupReportName,
                report = reportToExecute,
                reportname = reportToExecuteName,
                executionmode = WebUser.Profile.ExecutionMode,
                groupexecutionmode = defaultGroup.ExecutionMode,
                sessionId = HttpContext.Session.GetString(SessionIdKey),
                //Without login in the security file, the custom script checks the current password
                changepassword = Repository.Security.EnableChangePassword && (WebUser.Login != null || (!string.IsNullOrEmpty(Repository.Security.ChangePasswordScript) && !string.IsNullOrEmpty(WebUser.WebUserName))),
                accountlinks = Repository.Security.GetAccountLinks("profile", WebUser).Select(i => new SWIAccountLink() { index = i.Index, label = Repository.TranslateWeb(i.Label) }).ToList(),
                showresetpassword = Repository.Security.ResetPasswordActive,
                hasagent = WebUser.AgentConfiguration != null,
                aipanelopen = WebUser.Profile.AIPanelOpen,
                aipanelwidth = WebUser.Profile.AIPanelWidth,
                //The tokens authenticate the user from his login name
                hasmcp = WebUser.McpAgentConfigurations.Count > 0 && !string.IsNullOrEmpty(WebUser.WebUserName),
                webschedules = showWebSchedules() && !WebUser.IsGuest,
                guest = WebUser.IsGuest
            };

            if (!string.IsNullOrEmpty(profile.startupreport))
            {
                try
                {
                    getFileDetail(profile.startupreport);
                }
                catch
                {
                    profile.startupreport = "";
                    profile.startupreportname = "";
                }
            }
            if (!string.IsNullOrEmpty(profile.report))
            {
                try
                {
                    getFileDetail(profile.report);
                }
                catch
                {
                    profile.report = "";
                    profile.reportname = "";
                }
            }

            //Set default connections if several: only for a user who can choose them (the connections of the sources are not sent otherwise)
            profile.sources = new List<SWIMetaSource>();
            foreach (var source in Repository.Sources.Where(i => i.Connections.Count > 1 && profile.editconnections))
            {
                var swiSource = new SWIMetaSource() { GUID = source.GUID, name = source.Name, connectionGUID = source.ConnectionGUID };
                var defaultConnection = WebUser.Profile.Connections.FirstOrDefault(i => i.SourceGUID == source.GUID);
                if (defaultConnection != null) swiSource.connectionGUID = defaultConnection.ConnectionGUID;
                else swiSource.connectionGUID = ReportSource.DefaultRepositoryConnectionGUID;

                swiSource.connections.Add(new SWIConnection() { GUID = ReportSource.DefaultRepositoryConnectionGUID, name = $"{Repository.TranslateWeb("Repository connection")} ({Repository.TranslateConnection(source.Connection)})" });

                foreach (var connection in source.Connections)
                {
                    swiSource.connections.Add(new SWIConnection() { GUID = connection.GUID, name = Repository.TranslateConnection(connection) });
                }
                profile.sources.Add(swiSource);
            }
            return profile;
        }

        /// <summary>
        /// Start a session with the Web Report Server using the user name, password, token (may be optional according to the authentication configured on the server) and returns information of the logged user (SWIUserProfile).
        /// </summary>
        [ChangesData]
        public ActionResult SWILogin(string user, string password, string token)
        {
            writeDebug("SWILogin");
            try
            {
                if (WebUser == null || !WebUser.IsAuthenticated || (!string.IsNullOrEmpty(user) && WebUser.WebUserName != user) || (!string.IsNullOrEmpty(token) && WebUser.Token != token))
                {
                    CreateRepository();
                    SetWebUser(user, password, token);
                }
                //Each login starts a new AI agent conversation (the agent is re-created on its next use)
                setSessionValue(SessionAgent, null);

                if (!string.IsNullOrEmpty(WebUser.SecurityCode))
                {
                    //2FA check
                    return Json(new { securitycoderequired = true, message = WebUser.SecurityCodeMessage });
                }

                //Audit
                Audit.LogAudit(AuditType.Login, WebUser);
                Audit.LogEventAudit(AuditType.EventLoggedUsers, SealSecurity.AuthenticatedLoggedUserCount.ToString());

                return Json(getUserProfile());
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Check the security code for a 2 factors authentication
        /// </summary>
        [ChangesData]
        public ActionResult SWICheckSecurityCode(string code, bool trust = false)
        {
            writeDebug("SWICheckSecurityCode");

            try
            {
                if (WebUser == null || string.IsNullOrEmpty(WebUser.SecurityCode))
                {
                    return Json(new { login = true });
                }

                if (!WebUser.Security.TwoFAActive) throw new Exception(Translate("The Two-Factor Authentication is not enabled. Please check your configuration."));

                WebUser.WebSecurityCode = code;
                RazorHelper.CompileExecute(WebUser.Security.TwoFACheckScriptEffective, WebUser);

                if (WebUser.SecurityCodeTries == -1)
                {
                    //Force a re-login
                    CreateWebUser();
                    return Json(new { login = true });
                }

                if (!string.IsNullOrEmpty(WebUser.SecurityCode)) throw new ValidationException(Translate("Invalid code"));
                WebUser.StrongAuthentication = true;
                //New session key once the login is complete (session fixation)
                renewSessionKey();

                //Trust the browser: signed cookie, the next logins of the user from this browser skip the security code until its expiration
                //The cookie keeps one token per user (the last SealSecurity.TrustedBrowserMaxUsers users): switching of account does not forget the other users
                var security = WebUser.Security;
                if (trust && security.TwoFATrustActive && !string.IsNullOrEmpty(WebUser.WebUserName))
                {
                    var now = DateTime.UtcNow;
                    var cookie = SealSecurity.AddTrustedBrowserToken(getCookie(SealSecurity.TrustedBrowserCookieName), WebUser.WebUserName, security.ClearTrustedBrowserSecret, now.AddDays(security.TwoFATrustDays), now, out var cookieExpiry);
                    Response.Cookies.Append(SealSecurity.TrustedBrowserCookieName, cookie, new CookieOptions()
                    {
                        Expires = cookieExpiry,
                        HttpOnly = true,
                        Secure = Request.IsHttps,
                        SameSite = SameSiteMode.Lax,
                        Path = Request.PathBase.HasValue ? Request.PathBase.Value : "/"
                    });
                }

                //Log and Audit
                WebHelper.WriteLogEntryWeb(EventLogEntryType.SuccessAudit, WebUser.AuthenticationSummary);
                Audit.LogAudit(AuditType.Login, WebUser);
                Audit.LogEventAudit(AuditType.EventLoggedUsers, SealSecurity.AuthenticatedLoggedUserCount.ToString());

                return Json(getUserProfile());
            }
            catch (Exception ex)
            {
                if (WebUser != null) WebHelper.WriteLogEntryWeb(EventLogEntryType.FailureAudit, WebUser.AuthenticationSummary);
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Reset a user password
        /// </summary>
        [ChangesData]
        public ActionResult SWIResetPassword(string id)
        {
            writeDebug("SWIResetPassword");
            try
            {
                if (WebUser == null) CreateWebUser();

                if (string.IsNullOrEmpty(id)) throw new Exception("Invalid argument");
                if (!WebUser.Security.ResetPasswordActive) throw new Exception("The Reset Password feature is not enabled. Please check your configuration.");

                //The script runs with its own user: the user of the session is not changed by a request without authentication
                WebUser.Security.ExecuteResetPassword(id, Request);

                //Log and Audit
                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"Reset password sent for '{id}'");
                Audit.LogAudit(AuditType.Login, null, null, $"Reset password sent for '{id}'");

                return Json("");
            }
            catch (Exception ex)
            {
                HandleSWIException(ex);
                return Json(new { login = true });
            }
        }


        /// <summary>
        /// Re-init a user password from a reset password link
        /// </summary>
        [ChangesData]
        public ActionResult SWIResetPassword2(string guid, string token, string password1, string password2)
        {
            writeDebug("SWIResetPassword2");
            try
            {
                if (string.IsNullOrEmpty(guid) || string.IsNullOrEmpty(token)) throw new Exception("Invalid arguments");
                if (password1 != password2) throw new ValidationException(Translate("The two passwords do not match."));
                if (!Repository.Security.ResetPasswordActive) throw new Exception("The Reset Password feature is not enabled. Please check your configuration.");

                if (WebUser == null) CreateWebUser();
                //The script runs with its own user: the user of the session is not changed, the login is done afterwards with the new password
                var userName = WebUser.Security.ExecuteResetPassword2(guid, token, password1, Request);

                //Log and Audit
                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"Password reset for '{userName}'");
                Audit.LogAudit(AuditType.EventServer, null, null, $"Password reset for '{userName}'");

                return Json("");
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }
        /// <summary>
        /// Change a user password
        /// </summary>
        [ChangesData]
        public ActionResult SWIChangePassword(string password, string password1, string password2, string sessionId)
        {
            writeDebug("SWIChangePassword");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                var user = WebUser;

                if (!user.Security.EnableChangePassword) throw new Exception("The Change Password feature is not enabled. Please check your configuration.");
                var hasScript = !string.IsNullOrEmpty(user.Security.ChangePasswordScript);
                //Without login in the security file (e.g. accounts of a security provider), the script checks the current password
                if (user.Login == null && (!hasScript || string.IsNullOrEmpty(user.WebUserName))) throw new Exception("No login for the user");
                if (user.Login != null && !user.Login.CheckPassword(password)) throw new ValidationException(Translate("Invalid password."));
                if (password1 != password2) throw new ValidationException(Translate("The two passwords do not match."));

                if (hasScript)
                {
                    //Custom implementation
                    user.WebPassword = password1;
                    user.WebCurrentPassword = password;
                    try
                    {
                        RazorHelper.CompileExecute(user.Security.ChangePasswordScript, user);
                    }
                    finally
                    {
                        user.WebCurrentPassword = "";
                    }
                }
                else
                {
                    if (!Helper.IsPasswordComplex(password1)) throw new ValidationException(Translate("Your password must contain at least 8 characters, including at least one uppercase letter, one number, and one special character (e.g., !@#$%^&*)."));

                    user.Login.HashedPassword = password1;
                    user.Security.SaveToFile();

                    if (!string.IsNullOrEmpty(user.Login.Email))
                    {
                        var message = Repository.TranslateWeb("Your password has been changed.") + $" ({user.Login.Id})";
                        var from = ""; //Default of the device will be used
                        var to = user.Login.Email;
                        var subject = Repository.TranslateWeb("Seal Report Password Change");
                        var body = $"{message}<br>";
                        if (!Repository.SendNotificationEmail(from, to, subject, true, body)) throw new Exception("Unable to send email for Change Password.");
                    }
                }

                //Log and Audit
                var changedId = user.Login?.Id ?? user.WebUserName;
                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"Password changed for '{changedId}'");
                Audit.LogAudit(AuditType.EventServer, null, null, $"Password changed for '{changedId}'");


                return Json("");
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns the user name of the MCP access tokens of the current user (the name the Security Provider authenticates without password), checks that the MCP server is available for the user
        /// </summary>
        string checkMcpUser()
        {
            checkSWIAuthentication();
            if (WebUser.McpAgentConfigurations.Count == 0) throw new Exception(Translate("The MCP server is not available for your user."));
            if (string.IsNullOrEmpty(WebUser.WebUserName)) throw new Exception(Translate("The MCP access tokens are not available for your authentication."));
            return WebUser.WebUserName;
        }

        object getMcpTokensResult(string userName)
        {
            var configuration = Repository.AIConfiguration;
            // public URL of the MCP servers (McpPublicUrl if set: behind a proxy the request URL may differ, e.g. a path base the MCP endpoints do not have)
            var baseUrl = McpOAuth.GetPublicBaseUrl($"{Request.Scheme}://{Request.Host}{Request.PathBase}") + Startup.McpPath + "/";
            var now = DateTime.Now;
            string format(DateTime? date) => date == null ? "" : date.Value.ToString("g", Repository.CultureInfo);
            return new
            {
                maxdays = configuration.McpTokenMaxDays,
                agents = WebUser.McpAgentConfigurations.Select(a => new { name = Repository.RepositoryTranslate("AIAgentName", "*", a.Name), url = baseUrl + McpGateway.GetAgentSlug(a) }).ToList(),
                tokens = McpGateway.TokenStore.GetUserTokens(userName).Select(t =>
                {
                    var invalid = t.CheckValidity(now, configuration.McpTokenIdleDays);
                    return new { id = t.Id, name = t.Name, creation = format(t.Creation), expiration = t.Expiration == null ? Translate("Never") : format(t.Expiration), lastuse = format(t.LastUse), valid = invalid == null };
                }).ToList(),
                oauth = configuration.McpOAuthEnabled,
                authorizations = McpOAuth.Store.GetUserGrants(userName).Select(g =>
                {
                    var agent = McpOAuth.FindMcpAgent(g.AgentSlug);
                    var invalid = g.CheckValidity(now, configuration.McpTokenIdleDays);
                    return new { id = g.Id, name = g.ClientName, agent = agent != null ? Repository.RepositoryTranslate("AIAgentName", "*", agent.Name) : g.AgentSlug, creation = format(g.Creation), expiration = g.Expiration == null ? Translate("Never") : format(g.Expiration), lastuse = format(g.LastUse), valid = invalid == null };
                }).ToList()
            };
        }

        /// <summary>
        /// Returns the MCP access tokens of the user and the URLs of his MCP agents
        /// </summary>
        public ActionResult SWIGetMcpTokens(string sessionId)
        {
            writeDebug("SWIGetMcpTokens");
            try
            {
                SetSessionId(sessionId);
                return Json(getMcpTokensResult(checkMcpUser()));
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Creates a MCP access token for the user: valid for the number of days given (0 for no expiration, only if the server has no maximum validity). The token is returned once.
        /// </summary>
        [ChangesData]
        public ActionResult SWICreateMcpToken(string name, int days, string sessionId)
        {
            writeDebug("SWICreateMcpToken");
            try
            {
                SetSessionId(sessionId);
                var userName = checkMcpUser();
                var maxDays = Repository.AIConfiguration.McpTokenMaxDays;
                if (days < 0 || (maxDays > 0 && (days == 0 || days > maxDays))) throw new Exception(string.Format(Translate("The validity of the token must be between 1 and {0} days."), maxDays));
                var token = McpGateway.TokenStore.Create(userName, name, days == 0 ? null : DateTime.Now.AddDays(days), out var clearToken);

                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"MCP access token '{token.Name}' created for '{userName}'");
                Audit.LogAudit(AuditType.EventServer, WebUser, null, $"MCP access token '{token.Name}' created");
                return Json(new { token = clearToken, list = getMcpTokensResult(userName) });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Revokes a MCP access token of the user
        /// </summary>
        [ChangesData]
        public ActionResult SWIRevokeMcpToken(string id, string sessionId)
        {
            writeDebug("SWIRevokeMcpToken");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                //A token can be revoked even if the MCP server is no longer available for the user
                var userName = WebUser.WebUserName;
                if (!McpGateway.TokenStore.Revoke(userName, id)) throw new Exception(Translate("The access token has not been found."));

                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"MCP access token '{id}' revoked for '{userName}'");
                Audit.LogAudit(AuditType.EventServer, WebUser, null, $"MCP access token '{id}' revoked");
                return Json(WebUser.McpAgentConfigurations.Count > 0 && !string.IsNullOrEmpty(userName) ? getMcpTokensResult(userName) : null);
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        void checkRecentFiles()
        {
            //Clean reports
            WebUser.Profile.RecentReports.RemoveAll(i => i == null || !System.IO.File.Exists(getFullPath(i.Path)));
        }

        /// <summary>
        /// Returns the menu of the logged user.
        /// </summary>
        public ActionResult SWIGetRootMenu(string sessionId)
        {
            writeDebug("SWIGetRootMenu");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();

                WebUser.Profile.RecentReports.RemoveAll(i => i == null || !System.IO.File.Exists(getFullPath(i.Path)));
                WebUser.Profile.Favorites.RemoveAll(i => i == null || !System.IO.File.Exists(getFullPath(i.Path)));
                //No favorites for a guest: his profile lives only in the session
                if (WebUser.IsGuest) WebUser.Profile.Favorites.Clear();

                WebUser.WebMenu = new SWIWebMenu()
                {
                    recentreports = (from r in WebUser.Profile.RecentReports
                                     select new SWIMenuItem()
                                     {
                                         path = r.Path,
                                         viewGUID = r.ViewGUID,
                                         outputGUID = r.OutputGUID,
                                         name = r.Name
                                     }
                                         ).ToList(),
                    reports = new List<SWIMenuItem>(),
                    favorites = (from r in WebUser.Profile.Favorites
                                 select new SWIMenuItem()
                                 {
                                     path = r.Path,
                                     //Translate the file name like the report listing does, unless the user gave the favorite a custom label
                                     name = (r.Name == Path.GetFileNameWithoutExtension(r.Path)) ? Repository.TranslateFileName(getFullPath(r.Path)) : r.Name
                                 }
                                         ).ToList()
                };

                var profile = WebUser.Profile;
                var startUpReport = "";
                if (profile.OnStartup == StartupOptions.Default && WebUser.DefaultGroup?.OnStartup == StartupOptions.ExecuteReport) startUpReport = WebUser.DefaultGroup.StartupReport;
                else if (profile.OnStartup == StartupOptions.ExecuteReport) startUpReport = profile.StartUpReport;
                if (!string.IsNullOrEmpty(startUpReport))
                {
                    //Remove startup report as the link is available in the Product link
                    WebUser.WebMenu.recentreports.RemoveAll(i => i.path == FileHelper.ConvertOSFilePath(startUpReport));
                }

                //Apply menu scripts
                WebUser.ScriptNumber = 1;
                foreach (var group in WebUser.SecurityGroups.Where(i => !string.IsNullOrEmpty(i.MenuScript)).OrderBy(i => i.Name))
                {
                    RazorHelper.CompileExecute(group.MenuScript, WebUser);
                    WebUser.ScriptNumber++;
                }

                return Json(WebUser.WebMenu);
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns all the folders of the user (including Personal folders).
        /// </summary>
        public ActionResult SWIGetRootFolders(string sessionId)
        {
            writeDebug("SWIGetRootFolders");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                WebUser.SetFolders();
                return Json(WebUser.Folders);
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns the list of file names and details contained in a folder.
        /// </summary>
        public ActionResult SWIGetFolderDetail(string path, string sessionId)
        {
            writeDebug("SWIGetFolderDetail");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                var folderDetail = getFolderDetail(path, true);
                WebUser.Profile.LastFolder = path;
                WebUser.CurrentFolder = path;
                WebUser.SaveProfile();
                return Json(folderDetail);
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns the list of file names and details matching a search in the repository.
        /// </summary>
        public ActionResult SWISearch(string path, string pattern, string sessionId)
        {
            writeDebug("SWISearch");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                SWIFolder folder = getFolder(path);
                var files = new List<SWIFile>();
                path = folder.GetFullPath();
                searchFolder(folder, pattern, files);

                return Json(new SWIFolderDetail() { files = files });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Delete a sub-folder in the repository. The folder must be empty.
        /// </summary>
        [ChangesData]
        public ActionResult SWIDeleteFolder(string path, string sessionId)
        {
            writeDebug("SWIDeleteFolder");
            try
            {
                SetSessionId(sessionId);
                SWIFolder folder = getFolder(path);
                if (folder.manage != 2) throw new Exception("Error: no right to delete this folder");
                Directory.Delete(folder.GetFullPath());
                Audit.LogAudit(AuditType.FolderDelete, WebUser, folder.GetFullPath());
                return Json(new object { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Create a sub-folder in the repository.
        /// </summary>
        [ChangesData]
        public ActionResult SWICreateFolder(string path, string sessionId)
        {
            writeDebug("SWICreateFolder");
            try
            {
                SetSessionId(sessionId);
                SWIFolder folder = getFolder(path);
                if (folder.manage == 0) throw new Exception("Error: no right to create in this folder");
                //Forbid creating the recycle bin itself or any sub-folder inside it (system folder)
                var binPath = Repository.GetRecycleBinFolder(WebUser);
                var newFolderPath = folder.GetFullPath();
                if (newFolderPath.Equals(binPath, StringComparison.OrdinalIgnoreCase) || newFolderPath.StartsWith(binPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Error: cannot create a folder in the recycle bin");
                if (FileHelper.HasInvalidFileNameChars(Path.GetFileName(path))) throw new Exception(Translate("Error: the destination folder name contains invalid characters."));
                Directory.CreateDirectory(folder.GetFullPath());
                Audit.LogAudit(AuditType.FolderCreate, WebUser, folder.GetFullPath());
                return Json(new object { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Rename a sub-folder in the repository.
        /// </summary>
        [ChangesData]
        public ActionResult SWIRenameFolder(string source, string destination, string sessionId)
        {
            writeDebug("SWIRenameFolder");
            try
            {
                SetSessionId(sessionId);
                SWIFolder folderSource = getFolder(source);
                SWIFolder folderDest = getFolder(destination);
                if (folderSource.manage != 2 || folderDest.manage != 2) throw new Exception("Error: no right to rename this folder");
                //The rights are defined by path: a folder moved with its sub-folders must not leave the rights defined for one of them, nor take the rights of another root
                if (folderSource.IsPersonal != folderDest.IsPersonal || folderSource.IsRepository != folderDest.IsRepository) throw new Exception("Error: no right to rename this folder");
                if (WebUser.Security.HasFolderDefinedIn(folderSource, WebUser.SecurityGroups)) throw new ValidationException(Translate("Error: this folder cannot be renamed, the security defines rights for it or for one of its sub-folders."));
                if (!Directory.Exists(Path.GetDirectoryName(folderDest.GetFullPath()))) throw new Exception("Error: create the parent directory first");
                if (FileHelper.HasInvalidFileNameChars(Path.GetFileName(destination))) throw new Exception(Translate("Error: the destination folder name contains invalid characters."));
                Directory.Move(folderSource.GetFullPath(), folderDest.GetFullPath());
                Audit.LogAudit(AuditType.FolderRename, WebUser, folderSource.GetFullPath(), string.Format("Rename to '{0}'", folderDest.GetFullPath()));

                checkRecentFiles();
                WebUser.SaveProfile();

                return Json(new object { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns the views and outputs of a report.
        /// </summary>
        public ActionResult SWIGetReportDetail(string path, string sessionId)
        {
            writeDebug("SWIGetReportDetail");
            try
            {
                SetSessionId(sessionId);
                SWIFolder folder = getParentFolder(path);
                if (folder.right == 0) throw new Exception("Error: no right on this folder");

                var file = getFileDetail(path);
                if (file.right == 0) throw new Exception("Error: no right on this report or file");

                int effRight = file.right;
                string execPath = file.isshortcut ? resolveShortcut(path, out effRight) : path;
                string newPath = getFullPath(execPath);
                if (!System.IO.File.Exists(newPath)) throw new Exception("Report path not found");
                Repository repository = Repository;
                Report report = Report.LoadFromFile(newPath, repository, false);
                SWIReportDetail result = new SWIReportDetail
                {
                    views = (from i in report.Views.Where(i => i.WebExec && i.GUID != report.ViewGUID) select new SWIView() { guid = i.GUID, name = i.Name, displayname = report.TranslateViewName(i.Name) }).ToList(),
                    outputs = ((FolderRight)effRight >= FolderRight.ExecuteReportOuput) ? (from i in report.Outputs.Where(j => j.PublicExec || string.IsNullOrEmpty(j.UserName) || (!j.PublicExec && j.UserName == WebUser.Name)) select new SWIOutput() { guid = i.GUID, name = i.Name, displayname = report.TranslateOutputName(i.Name) }).ToList() : new List<SWIOutput>()
                };
                if (result.views.Count == 0 && result.outputs.Count == 0) result.views = (from i in report.Views.Where(i => i.WebExec) select new SWIView() { guid = i.GUID, name = i.Name, displayname = report.TranslateViewName(i.Name) }).ToList();

                //Web schedules of the user for this report (without the right, they are still listed in 'My schedules' to be deleted)
                result.canschedule = WebUser.CanUseWebSchedules && (FolderRight)effRight >= FolderRight.Schedule && !folder.IsRepository;
                if (result.canschedule)
                {
                    result.webschedules = getUserWebSchedules().Where(i => i.ReportGUID == report.GUID).OrderBy(i => i.Name).Select(i => toSWIWebSchedule(i, false)).ToList();
                    //Label of the link creating a schedule, set by the Schedule Check Script (e.g. 'Create an alert...')
                    if (!string.IsNullOrEmpty(repository.Configuration.ScheduleCheckScript)) result.schedulelabel = prepareNewWebSchedule(report, execPath, null).LinkLabel;
                }
                //Schedules defined in the report file (e.g. Schedule for Tasks), edited by a user having the right Edit on the report
                if (canEditReportSchedules(folder, effRight)) result.reportschedules = getSWIReportSchedules(report, path);

                return Json(result);

            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Delete files or reports from the repository.
        /// </summary>
        [ChangesData]
        public ActionResult SWIDeleteFiles(string paths, string sessionId)
        {
            writeDebug("SWIDeleteFiles");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (string.IsNullOrEmpty(paths)) throw new Exception("Error: paths must be supplied");

                foreach (var path in paths.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n'))
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        SWIFolder folder = getParentFolder(path);
                        if ((FolderRight)folder.right != FolderRight.Edit) throw new Exception("Error: no right to edit in this folder");

                        var file = getFileDetail(path);
                        //the management right of a shortcut (.srln) is the right on its own folder, not the resolved target
                        int manageRight = file.isshortcut ? folder.right : file.right;
                        if ((FolderRight)manageRight != FolderRight.Edit) throw new Exception("Error: no right to edit this report or file");

                        string fullPath = getFullPath(path);
                        if (FileHelper.IsReportFile(fullPath) && FileHelper.ReportHasSchedule(fullPath))
                        {
                            //Delete schedules...
                            var report = Report.LoadFromFile(fullPath, Repository, false);
                            report.Schedules.Clear();
                            report.SynchronizeTasks();
                        }

                        //Copy to recycle bin before deleting (skip if already in bin)
                        var bin = Repository.GetRecycleBinFolder(WebUser);
                        if (!fullPath.StartsWith(bin + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        {
                            var binDest = Path.Combine(bin, $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Path.GetFileName(fullPath)}");
                            System.IO.File.Copy(fullPath, binDest, overwrite: true);
                        }

                        FileHelper.DeleteFile(fullPath);

                        Audit.LogAudit(AuditType.FileDelete, WebUser, path);

                        checkRecentFiles();
                        WebUser.SaveProfile();
                    }
                }
                return Json(new object { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Empty the current user's recycle bin: permanently delete all items it contains.
        /// </summary>
        [ChangesData]
        public ActionResult SWIEmptyRecycleBin(string sessionId)
        {
            writeDebug("SWIEmptyRecycleBin");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (WebUser.PersonalFolderRight == PersonalFolderRight.None || WebUser.PersonalFolderRight == PersonalFolderRight.Execute) throw new Exception("Error: no right to delete in the personal folder");

                var bin = Repository.GetRecycleBinFolder(WebUser);
                foreach (var file in Directory.GetFiles(bin))
                {
                    FileHelper.DeleteFile(file);
                    Audit.LogAudit(AuditType.FileDelete, WebUser, file);
                }
                return Json(new object { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Move a file or a report in the repository.
        /// </summary>
        [ChangesData]
        public ActionResult SWIMoveFile(string source, string destination, bool copy, string sessionId)
        {
            writeDebug("SWIMoveFile");
            try
            {
                SetSessionId(sessionId);

                SWIFolder folderSource = getParentFolder(source);
                if (folderSource.right == 0) throw new Exception("Error: no right on this folder");
                if (!copy && (FolderRight)folderSource.right != FolderRight.Edit) throw new Exception("Error: no edit right on this folder");

                var file = getFileDetail(source);
                if (file.right == 0) throw new Exception("Error: no right on this report or file");
                //the management right of a shortcut (.srln) is the right on its own folder, not the resolved target
                int manageRight = file.isshortcut ? folderSource.right : file.right;
                if (!copy && (FolderRight)manageRight != FolderRight.Edit) throw new Exception("Error: no right to edit this report or file");
                //The copy of a report gives access to its definition
                if (copy && file.isreport && !file.isshortcut && (FolderRight)file.right != FolderRight.Edit && !file.reportdownload) throw new Exception("Error: no right to download the report definition.");

                SWIFolder folderDest = getParentFolder(destination);
                if ((FolderRight)folderDest.right != FolderRight.Edit) throw new Exception("Error: no right to edit on the destination folder");


                string sourcePath = getFullPath(source);
                string destinationPath = getFullPath(destination);
                if (!System.IO.File.Exists(sourcePath)) throw new Exception("Error: source path is incorrect");
                if (FileHelper.HasInvalidFileNameChars(Path.GetFileName(destinationPath)) || FileHelper.HasScriptReportName(Path.GetFullPath(destinationPath))) throw new Exception(Translate("Error: the destination file name contains invalid characters."));
                //Repository folders accept report files as plain files, other files-only folders reject them
                if (folderDest.files && !folderDest.IsRepository && (FileHelper.IsReportFile(sourcePath) || (file.isshortcut && file.isreport))) throw new Exception(Translate("Warning: only files (and not reports) can be copied to this folder."));
                //A report moved or copied keeps its content (allowed), but a file renamed or copied as a report is checked as a new report against the report code level of the user
                var reportExtension = "." + Repository.SealReportFileExtension;
                //Extensions of the normalized paths: on Windows, trailing dots and spaces of a file name are removed when the file is written
                if (Path.GetFullPath(destinationPath).EndsWith(reportExtension, StringComparison.OrdinalIgnoreCase) && !Path.GetFullPath(sourcePath).EndsWith(reportExtension, StringComparison.OrdinalIgnoreCase))
                {
                    var messages = ReportCodeGuard.Check(System.IO.File.ReadAllBytes(sourcePath), WebUser.ReportCodeLevel, WebUser);
                    if (messages.Count > 0)
                    {
                        ReportCodeGuard.LogRefusal(WebUser, destinationPath, WebUser.ReportCodeLevel, messages, "Web move/copy");
                        throw new Exception(string.Format(Translate("Error: the file cannot be renamed as a report, it contains content above your authorization level ({0}): {1}"), WebUser.ReportCodeLevel, string.Join("; ", messages)));
                    }
                }
                if (System.IO.File.Exists(destinationPath) && copy) destinationPath = FileHelper.GetUniqueFileName(Path.GetDirectoryName(destinationPath), Path.GetFileNameWithoutExtension(destinationPath) + " - Copy" + Path.GetExtension(destinationPath), Path.GetExtension(destinationPath));

                bool hasSchedule = (FileHelper.IsReportFile(sourcePath) && FileHelper.ReportHasSchedule(sourcePath));
                if (file.isreport && !file.isshortcut)
                {
                    if (copy)
                    {
                        //Change GUIDs
                        var report = Report.LoadFromFile(sourcePath, Repository, false);
                        report.InitGUIDs();
                        report.FilePath = destinationPath;
                        report.SaveToFile();
                    }
                    else
                    {
                        //Simple report move
                        FileHelper.MoveFile(sourcePath, destinationPath, copy);
                        if (hasSchedule)
                        {
                            //Re-init schedules...
                            var report = Report.LoadFromFile(destinationPath, Repository, false);
                            report.SynchronizeTasks();

                        }
                    }
                }
                else
                {
                    //Simple file move/copy
                    FileHelper.MoveFile(sourcePath, destinationPath, copy);
                    if (!copy && hasSchedule)
                    {
                        //A report moved as a plain file (e.g. from a repository folder): re-init its schedules
                        var report = Report.LoadFromFile(destinationPath, Repository, false);
                        report.SynchronizeTasks();
                    }
                }

                if (copy) Audit.LogAudit(AuditType.FileCopy, WebUser, sourcePath, string.Format("Copy to '{0}'", destinationPath));
                else Audit.LogAudit(AuditType.FileMove, WebUser, sourcePath, string.Format("Move to '{0}'", destinationPath));

                checkRecentFiles();
                WebUser.SaveProfile();

                return Json(new object { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Create a shortcut (.srln) in a folder referencing a source report or file.
        /// </summary>
        [ChangesData]
        public ActionResult SWICreateShortcut(string source, string destination, string sessionId)
        {
            writeDebug("SWICreateShortcut");
            try
            {
                SetSessionId(sessionId);

                //the source must be readable
                SWIFolder folderSource = getParentFolder(source);
                if (folderSource.right == 0) throw new Exception("Error: no right on this folder");

                var file = getFileDetail(source);
                if (file.right == 0) throw new Exception("Error: no right on this report or file");
                //the shortcut is named after the source, a shortcut of a shortcut references the target of the source shortcut
                string shortcutName = Path.GetFileNameWithoutExtension(source);
                if (file.isshortcut) source = resolveShortcut(source, out _);

                //the destination folder must be editable
                SWIFolder folderDest = getParentFolder(destination);
                if ((FolderRight)folderDest.right != FolderRight.Edit) throw new Exception("Error: no right to edit on the destination folder");

                string sourceFullPath = getFullPath(source);
                if (!System.IO.File.Exists(sourceFullPath)) throw new Exception("Error: source path is incorrect");
                if (folderDest.files && FileHelper.IsReportFile(sourceFullPath)) throw new Exception(Translate("Warning: only files (and not reports) can be copied to this folder."));

                //build a unique .srln file
                string destDir = Path.GetDirectoryName(getFullPath(destination));
                string shortcutFileName = shortcutName + "." + Repository.SealReportShortcutFileExtension;
                if (FileHelper.HasInvalidFileNameChars(shortcutFileName) || FileHelper.HasScriptReportName(shortcutFileName)) throw new Exception(Translate("Error: the destination file name contains invalid characters."));
                string finalFullPath = FileHelper.GetUniqueFileName(destDir, shortcutFileName, "." + Repository.SealReportShortcutFileExtension);

                var shortcut = new ReportShortcut()
                {
                    TargetPath = FileHelper.ConvertOSFilePath(source),
                    CreatedBy = WebUser.Name
                };
                shortcut.SaveToFile(finalFullPath);

                Audit.LogAudit(AuditType.ShortcutCreate, WebUser, sourceFullPath, string.Format("Create shortcut '{0}'", finalFullPath));

                return Json(new object { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Execute a report into a report result and returns the result. Check API of Seal Web Interface for more information.
        /// </summary>
        public ActionResult SWExecuteReportToResult(string path, string viewGUID, string outputGUID, string format, string sessionId)
        {
            writeDebug("SWExecuteReportToResult");
            try
            {
                if (!CheckAuthentication(sessionId)) return _loginContentResult;

                SWIFolder folder = getParentFolder(path);
                if (folder.right == 0) throw new Exception("Error: no right on this folder");
                if (!string.IsNullOrEmpty(outputGUID) && (FolderRight)folder.right == FolderRight.Execute) throw new Exception("Error: no right to execute output on this folder");

                var file = getFileDetail(path);
                if (file.right == 0) throw new Exception("Error: no right on this report or file");
                if (!string.IsNullOrEmpty(outputGUID) && (FolderRight)file.right == FolderRight.Execute) throw new Exception("Error: no right to execute output on this report");

                string filePath = getFullPath(path);
                if (!file.isreport || !FileHelper.IsReportFile(filePath) || !System.IO.File.Exists(filePath)) throw new ValidationException(Translate("The report does not exist"));
                Repository repository = Repository.CreateFast();
                Report report = Report.LoadFromFile(filePath, repository);

                var execution = initReportExecution(report, viewGUID, outputGUID, true);
                execution.Execute();
                while (report.Status != ReportStatus.Executed && !report.HasErrors && !report.Cancel) Thread.Sleep(100);

                ActionResult result = null;
                if (!string.IsNullOrEmpty(outputGUID))
                {
                    result = getFileResult(report.ResultFilePath, report);
                }
                else
                {
                    string fileResult = "";
                    if (string.IsNullOrEmpty(format)) format = "html";
                    ReportFormat f;
                    if (!Enum.TryParse(format, out f)) f = ReportFormat.html;
                    fileResult = execution.GenerateResult(f);
                    result = getFileResult(fileResult, report);
                }
                report.PreInputRestrictions.Clear();

                return result;
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Execute a report and returns the report html display result content (e.g. html with prompted restrictions). Check API of Seal Web Interface for more information.
        /// </summary>
        public ActionResult SWExecuteReport(string path, string viewGUID, string outputGUID, bool? fromMenu, string sessionId, string scheduleGUID = null, bool scheduleRestrictions = false)
        {
            writeDebug("SWExecuteReport");
            try
            {
                //No path (e.g. a report tab reloaded or restored by the browser without the posted form): back to the main page
                if (string.IsNullOrEmpty(path) && fromMenu != true) return Redirect(Url.Content("~/"));
                //From the menu of the main page, the user is always in the session: no user means that the session was lost (expired, server restarted).
                //The user must not be authenticated again silently (e.g. as Guest when the guests are allowed): the main page is reloaded.
                SetSessionId(sessionId);
                if (fromMenu == true && WebUser == null) throw new SessionLostException(Translate("Your session has expired, please log in again."));
                //Report opened in a new window: the redirection to the main page must be served as HTML (as text, the browser shows the script)
                if (!CheckAuthentication(sessionId)) return _loginContentResult;

                Report report = null;
                Repository repository = null;

                SWIFolder folder = getParentFolder(path);
                if (folder.right == 0) throw new Exception("Error: no right on this folder");

                var file = getFileDetail(path);
                if (file.right == 0) throw new Exception("Error: no right on this report or file");

                int effRight = file.right;
                string execPath = file.isshortcut ? resolveShortcut(path, out effRight) : path;
                if (!string.IsNullOrEmpty(outputGUID) && (FolderRight)effRight == FolderRight.Execute) throw new Exception("Error: no right to execute output on this report");

                string filePath = getFullPath(execPath);
                //Only a report file can be executed: the content of the other files is not checked when they are uploaded
                if (!file.isreport || !FileHelper.IsReportFile(filePath) || !System.IO.File.Exists(filePath)) throw new ValidationException(Translate("The report does not exist"));
                repository = Repository.CreateFast();
                report = Report.LoadFromFile(filePath, repository);
                report.OnlyBody = (fromMenu != null && fromMenu.Value);

                if (!string.IsNullOrEmpty(scheduleGUID))
                {
                    //Web schedule of the user executed now: its output is injected in the report
                    checkWebScheduleUser();
                    if ((FolderRight)effRight < FolderRight.Schedule) throw new ValidationException(Translate("You have no right to schedule this report"));
                    var webSchedule = getUserWebSchedule(scheduleGUID);
                    if (webSchedule.ReportGUID != report.GUID) throw new Exception("Error: invalid schedule for this report");
                    if (scheduleRestrictions)
                    {
                        //Edition of the restriction values of the schedule: the report is executed without the output
                        webSchedule.Output.ApplyRestrictions(report);
                        report.WebScheduleGUID = webSchedule.GUID;
                        outputGUID = null;
                    }
                    else
                    {
                        var refusal = Repository.Configuration.CheckSchedule(report, webSchedule, ScheduleCheckMoment.ExecuteNow, WebUser);
                        if (refusal != null) throw new ValidationException(refusal);
                        webSchedule.InjectWebSchedule(report);
                        //Schedule for the tasks only: the report is executed with its default view
                        outputGUID = webSchedule.Output.IsTasksOnly ? null : webSchedule.GUID;
                    }
                }

                var execution = initReportExecution(report, viewGUID, outputGUID, false);
                execution.RenderHTMLDisplayForViewer();

                if (string.IsNullOrEmpty(scheduleGUID)) WebUser.Profile.SetRecentReports(execPath, report, viewGUID, outputGUID);
                WebUser.SaveProfile();

                if (fromMenu != null && fromMenu.Value) return Json(System.IO.File.ReadAllText(report.HTMLDisplayFilePath));
                return getFileResult(report.HTMLDisplayFilePath, report);
            }
            catch (Exception ex)
            {
                //From the menu: JSON error shown as a message by the main page (not an HTML page inserted in the report body)
                if (fromMenu == true) return HandleSWIException(ex);
                return HandleException(ex);
            }
        }

        /// <summary>
        /// View a file published in the repository.
        /// </summary>
        public ActionResult SWViewFile(string path, string sessionId)
        {
            writeDebug("SWViewFile");
            try
            {
                //No path (e.g. a file tab reloaded or restored by the browser without the posted form): back to the main page
                if (string.IsNullOrEmpty(path)) return Redirect(Url.Content("~/"));
                if (!CheckAuthentication(sessionId)) return _loginContentResult;

                SWIFolder folder = getParentFolder(path);
                if (folder.right == 0) throw new Exception("Error: no right on this folder");

                var file = getFileDetail(path);
                if (file.right == 0) throw new Exception("Error: no right on this report or file");
                //Per-file right: the folder allows report definition download and, for a shortcut, the target folder allows it too
                if (file.isreport && !file.reportdownload) throw new Exception("Error: no right to download the report definition.");
                int effRight;
                string viewPath = file.isshortcut ? resolveShortcut(path, out effRight) : path;
                //A HTML file of the repository is not a page of the application: its scripts run in an isolated origin, without access to the session of the user
                Response.Headers["Content-Security-Policy"] = "sandbox allow-scripts allow-forms allow-modals allow-downloads allow-popups allow-popups-to-escape-sandbox";
                return getFileResult(getFullPath(viewPath), null);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// View the help file when the Web Help Link of the configuration names a file of the repository.
        /// </summary>
        public ActionResult SWIViewHelpFile()
        {
            writeDebug("SWIViewHelpFile");
            try
            {
                if (!CheckAuthentication(null)) return _loginContentResult;

                var path = Repository.WebHelpFilePath;
                if (path == null) throw new Exception("Error: no help file in the repository");
                //Shown inline (no download name) so a PDF or an HTML page opens in the browser tab
                if (!new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider().TryGetContentType(path, out string contentType)) contentType = "application/octet-stream";
                return File(System.IO.File.ReadAllBytes(path), contentType);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }


        /// <summary>
        /// Upload a file in a repository folder.
        /// </summary>
        [ChangesData]
        public ActionResult SWUploadFile(string sessionId)
        {
            writeDebug("SWUploadFile");
            try
            {
                if (!CheckAuthentication(sessionId)) return Content(_loginContent);
                if (!Request.HasFormContentType) throw new Exception("No file to upload");

                var path = Request.Form["path"];
                SWIFolder folder = getFolder(path);
                if (Request.Form.Files.Count == 0) throw new Exception("No file to upload");
                if ((FolderRight)folder.right != FolderRight.Edit) throw new Exception("Error: no right to upload file on this folder");
                if (!folder.upload) throw new Exception("Error: upload is not allowed on this folder");


                var file = Request.Form.Files[0];
                //Check the file name
                var fileName = Path.GetFileName((file.FileName ?? "").Replace('\\', '/'));
                if (string.IsNullOrWhiteSpace(fileName) || fileName == "." || fileName == ".." || FileHelper.HasInvalidFileNameChars(fileName)) throw new Exception(Translate("Error: the destination file name contains invalid characters."));
                var folderPath = Path.GetFullPath(folder.GetFullPath());
                //Saving the file
                var finalPath = Path.GetFullPath(FileHelper.GetUniqueFileName(Path.Combine(folderPath, fileName)));
                if (!finalPath.StartsWith(Path.TrimEndingDirectorySeparator(folderPath) + Path.DirectorySeparatorChar)) throw new Exception("Error: invalid path");
                if (FileHelper.HasScriptReportName(finalPath)) throw new Exception(Translate("Error: the destination file name contains invalid characters."));
                byte[] content;
                using (var memory = new MemoryStream())
                {
                    file.CopyTo(memory);
                    content = memory.ToArray();
                }
                //Upload Check Script of the server configuration: allowed files, size, quota of the user... (nothing is written when refused)
                var uploadCheck = new UploadCheck() { User = WebUser, FolderPath = path.ToString(), FilePath = finalPath, FileName = fileName, Size = content.LongLength, Header = content.Take(4096).ToArray() };
                var uploadRefusal = Repository.Configuration.CheckUpload(uploadCheck);
                if (uploadRefusal != null) throw new Exception(uploadRefusal);
                //A report is checked against the report code level of the user: no SQL or script above his level (there is no saved version to compare with)
                //Extension of the final path (normalized: on Windows, trailing dots and spaces of the file name are removed)
                if (finalPath.EndsWith("." + Repository.SealReportFileExtension, StringComparison.OrdinalIgnoreCase))
                {
                    var messages = ReportCodeGuard.Check(content, WebUser.ReportCodeLevel, WebUser);
                    if (messages.Count > 0)
                    {
                        ReportCodeGuard.LogRefusal(WebUser, finalPath, WebUser.ReportCodeLevel, messages, "Web upload");
                        throw new Exception(string.Format(Translate("Error: the report cannot be uploaded, it contains content above your authorization level ({0}): {1}"), WebUser.ReportCodeLevel, string.Join("; ", messages)));
                    }
                }
                System.IO.File.WriteAllBytes(finalPath, content);
                //FileName: name of the file written (a unique name when a file of the same name exists)
                return Json(new { Status = true, Message = Translate("The file has been uploaded."), FileName = Path.GetFileName(finalPath) });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Mark/Unmark report as favorite.
        /// </summary>
        [ChangesData]
        public ActionResult SWMarkFavorite(string path, string sessionId)
        {
            writeDebug("SWMarkFavorite");
            try
            {
                if (!CheckAuthentication(sessionId)) return Content(_loginContent);
                if (WebUser.IsGuest) throw new Exception("Error: favorites are not available without an account");

                SWIFolder folder = getFolder(path);
                if ((FolderRight)folder.right == FolderRight.None) throw new Exception("Error: no right on this folder");

                //favorites are recorded against the resolved target for shortcuts
                string favPath = path;
                if (FileHelper.IsShortcutFile(FileHelper.ConvertOSFilePath(path)))
                {
                    int effRight;
                    favPath = resolveShortcut(path, out effRight);
                }
                WebUser.Profile.MarkFavorite(favPath);
                WebUser.SaveProfile();

                return Json(new { Message = Translate("The favorite has been updated") });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Remove a report from the recent reports list.
        /// </summary>
        [ChangesData]
        public ActionResult SWIRemoveRecentReport(string path, string sessionId)
        {
            writeDebug("SWIRemoveRecentReport");
            try
            {
                if (!CheckAuthentication(sessionId)) return Content(_loginContent);

                string recentPath = FileHelper.ConvertOSFilePath(path);
                WebUser.Profile.RecentReports.RemoveAll(i => i == null || i.Path == recentPath);
                WebUser.SaveProfile();

                return Json(new { Message = Translate("The recent report has been removed") });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Rename the personal display label of a favorite report. Only the entry stored in the
        /// user's profile is changed; the underlying report file is not modified.
        /// </summary>
        [ChangesData]
        public ActionResult SWIRenameFavoriteReport(string path, string newName, string sessionId)
        {
            writeDebug("SWIRenameFavoriteReport");
            try
            {
                if (!CheckAuthentication(sessionId)) return Content(_loginContent);
                if (WebUser.IsGuest) throw new Exception("Error: favorites are not available without an account");

                newName = (newName ?? "").Trim();
                if (string.IsNullOrEmpty(newName)) throw new Exception("Error: the name cannot be empty");

                string favPath = FileHelper.ConvertOSFilePath(path);
                var item = WebUser.Profile.Favorites.FirstOrDefault(i => i != null && i.Path == favPath);
                if (item == null) throw new Exception("Error: favorite not found");

                item.Name = newName;
                WebUser.SaveProfile();

                return Json(new { name = newName, Message = Translate("The favorite has been renamed") });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        /// <summary>
        /// Logout of the user of the session: audit, session cleared, new user without login (shared by SWILogout and AccountLogout)
        /// </summary>
        void logoutWebUser()
        {
            if (WebUser != null) WebUser.Logout();
            //Audit
            Audit.LogAudit(AuditType.Logout, WebUser);
            Audit.LogEventAudit(AuditType.EventLoggedUsers, SealSecurity.AuthenticatedLoggedUserCount.ToString());
            //Clear session
            NavigationContext.Navigations.Clear();
            setSessionValue(SessionUser, null);
            setSessionValue(SessionNavigationContext, null);
            setSessionValue(SessionUploadedFiles, null);
            setSessionValue(SessionAgent, null);
            setSessionValue(SessionAgentConfiguration, null);
            CreateWebUser();

            //SignOut
            if (AuthenticationConfig.Enabled)
            {
                SignOut("Cookies", "oidc");
            }
        }

        /// <summary>
        /// Clear the current user session.
        /// </summary>
        [ChangesData]
        public ActionResult SWILogout(string sessionId)
        {
            writeDebug("SWILogout");

            try
            {
                SetSessionId(sessionId);
                logoutWebUser();
                return Json(new { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Set the culture for the logged user.
        /// </summary>
        [ChangesData]
        public ActionResult SWISetUserProfile(string culture, string onStartup, string startupReport, string startupReportName, string executionMode, string[] connections, string sessionId)
        {
            writeDebug("SWISetUserProfile");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (!WebUser.DefaultGroup.EditProfile) throw new Exception("No right to change the profile");

                if (string.IsNullOrEmpty(culture))
                {
                    WebUser.Profile.Culture = "";
                    if (!string.IsNullOrEmpty(WebUser.DefaultGroup.Culture)) Repository.SetCultureInfo(WebUser.DefaultGroup.Culture);
                    else Repository.ResetCultureInfo();
                }
                else
                {
                    if (!Repository.SetCultureInfo(culture)) throw new Exception("Invalid culture name:" + culture);
                    WebUser.Profile.Culture = culture;
                }

                var onStartupVal = StartupOptions.Default;
                if (Enum.TryParse(onStartup, out onStartupVal))
                {
                    //The startup report must be a report that the user can execute (error if not found or no right)
                    if (onStartupVal == StartupOptions.ExecuteReport)
                    {
                        if (string.IsNullOrEmpty(startupReport)) throw new Exception(Translate("No report to execute at startup"));
                        startupReport = getFileDetail(startupReport).path;
                    }
                    WebUser.Profile.OnStartup = onStartupVal;
                    WebUser.Profile.StartUpReport = startupReport;
                    WebUser.Profile.StartupReportName = startupReportName;
                }

                var execMode = ExecutionMode.Default;
                if (Enum.TryParse(executionMode, out execMode))
                {
                    WebUser.Profile.ExecutionMode = execMode;
                }

                //Without the right to choose the connections, the connections sent are ignored
                WebUser.Profile.Connections.Clear();
                foreach (var connection in WebUser.EditConnections ? connections ?? new string[0] : new string[0])
                {
                    var guids = connection.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
                    if (guids.Length == 2) WebUser.Profile.Connections.Add(new DefaultConnection() { SourceGUID = guids[0], ConnectionGUID = guids[1] });

                }
                if (!WebUser.SaveProfile()) throw new Exception("Unable to save Profile. Check logs for detail.");

                return Json(new { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns the profile information of the logged user.
        /// </summary>
        public ActionResult SWIGetUserProfile(string sessionId)
        {
            writeDebug("SWIGetUserProfile");
            try
            {
                SetSessionId(sessionId);
                if (WebUser == null || !WebUser.IsAuthenticated) return Json(getNotAuthenticatedProfile());

                return Json(getUserProfile());
            }
            catch
            {
                //not authenticated
                return Json(getNotAuthenticatedProfile());
            }
        }

        /// <summary>
        /// Return the list of Cultures available
        /// </summary>
        /// <returns></returns>
        public ActionResult SWIGetCultures()
        {
            writeDebug("SWIGetCultures");
            try
            {
                checkSWIAuthentication();
                var allCultures = CultureInfo.GetCultures(CultureTypes.AllCultures);

                var cultures = Repository.Configuration.WebCultures;
                if (cultures.Count == 0)
                {
                    var langs = Repository.GetInstalledTranslationLanguages();
                    foreach (var lang in langs)
                    {
                        foreach (var cultureInfo in allCultures.Where(i => i.TwoLetterISOLanguageName == lang))
                        {
                            cultures.Add(cultureInfo.EnglishName);
                        }
                    }
                }

                var result = new List<SWIItem>();
                foreach (var culture in cultures)
                {
                    var cultureInfo = allCultures.FirstOrDefault(i => i.EnglishName == culture);
                    if (cultureInfo == null) cultureInfo = allCultures.FirstOrDefault(i => i.Name == culture);
                    if (cultureInfo != null) result.Add(new SWIItem() { id = cultureInfo.EnglishName, val = string.Format("{0} - {1}", cultureInfo.NativeName, cultureInfo.EnglishName) });
                }
                return Json(result.OrderBy(i => i.val).ToArray());
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Translate a text either from the public translations or the repository translations. If the optional parameter instance is not empty, the repository translations are used.
        /// </summary>
        public ActionResult SWITranslate(string context, string instance, string reference, string sessionId)
        {
            writeDebug("SWITranslate");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (!string.IsNullOrEmpty(instance)) return Json(new { text = Repository.RepositoryTranslate(context, instance, reference) });
                return Json(new { text = Repository.Translate(context, reference) });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Clears the AI Agent conversation history stored in the current session.
        /// </summary>
        [ChangesData]
        public ActionResult SWIClearAIAgent(string sessionId)
        {
            writeDebug("SWIClearAIAgent");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                Agent.Clear();
                return Json(new { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Rewinds the current AI Agent conversation to just before the selected user turn:
        /// removes that user message and everything after it from the session history.
        /// Returns the removed user message text so the caller can re-populate the input box.
        /// </summary>
        [ChangesData]
        public ActionResult SWIRewindAIAgent(int userMessageIndex, string sessionId)
        {
            writeDebug("SWIRewindAIAgent");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                var message = Agent.RewindToUserMessage(userMessageIndex);
                return Json(new { message = message ?? "" });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns the list of sample prompts defined for the current session's AI Agent.
        /// Falls back to the default agent configuration when no conversation has started yet.
        /// </summary>
        public ActionResult SWIGetAIAgentSamplePrompts(string sessionId)
        {
            writeDebug("SWIGetAIAgentSamplePrompts");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();

                var agent = Agent;
                List<string> prompts = new List<string>();
                if (agent != null)
                {
                    prompts = agent.GetSamplePrompts()
                        .Select(p => Repository.RepositoryTranslate("AISamplePrompt", "*", p)).ToList();
                }

                return Json(new { prompts = prompts });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        // ----------------------------------------------------------------
        //  Agent chat persistence  (_Agents/{GUID}/Recents + _Agents/{GUID}/Favorites)
        // ----------------------------------------------------------------

        /// <summary>
        /// Returns the GUID of the currently active agent without creating an
        /// <see cref="AIAgent"/> instance.  Respects the user-selected GUID stored in
        /// <see cref="SessionAgentConfiguration"/>; falls back to the user's default agent
        /// (server Default Agent if set and assigned to the user, else the first assigned agent).
        /// </summary>
        string CurrentAgentGUID
        {
            get
            {
                var selectedGuid = getSessionValue(SessionAgentConfiguration) as string;
                if (!string.IsNullOrEmpty(selectedGuid) &&
                    WebUser.AgentConfigurations.Any(a => a.GUID == selectedGuid))
                    return selectedGuid;
                return WebUser.DefaultAgentConfiguration?.GUID ?? string.Empty;
            }
        }

        /// <summary>
        /// Returns the full path to one of the _Agents/{GUID} sub-folders (Recents or Favorites)
        /// for the current user and the currently active agent, creating it on demand.
        /// </summary>
        string GetAgentSubFolder(string subFolder)
        {
            var guid = CurrentAgentGUID;
            var path = Path.Combine(Repository.GetPersonalFolder(WebUser),
                                    AgentFolders.FolderName,
                                    guid,
                                    subFolder);
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
            return path;
        }

        /// <summary>
        /// Saves the current agent conversation (taken from the server session) to a
        /// file in _Agents/{GUID}/Recents.  Old entries beyond <paramref name="maxRecents"/>
        /// are pruned (oldest-first).
        /// </summary>
        /// <param name="name">Human-readable chat name used as the file name.</param>
        /// <param name="infosJson">JSON-serialised array of StringPair objects (Type, Name, Description, Instance …).</param>
        [ChangesData]
        public ActionResult SAISaveAgentChat(string name, string infosJson, string sessionId, int maxRecents = 20, bool generateName = false)
        {
            writeDebug("SAISaveAgentChat");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (string.IsNullOrWhiteSpace(name)) throw new Exception("name is required");

                var agent = Agent;
                if (agent == null) throw new Exception("No active agent session to save.");

                var infos = string.IsNullOrWhiteSpace(infosJson)
                    ? new List<StringPair>()
                    : JsonConvert.DeserializeObject<List<StringPair>>(infosJson) ?? new List<StringPair>();

                // On the first save, ask the AI to summarise the conversation into a friendly
                // title. Falls back to the caller-supplied name when generation fails.
                if (generateName)
                {
                    var title = agent.GenerateTitle();
                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        name = title;
                        var nameInfo = infos.FirstOrDefault(i => i.Key == "Name");
                        if (nameInfo != null) nameInfo.Value = title;
                        else infos.Add(new StringPair { Key = "Name", Value = title });
                    }
                }

                var recentsFolder = GetAgentSubFolder(AgentFolders.Recents);
                var fileName = Helper.CleanFileName(name) + AgentFolders.FileExt;
                var filePath = Path.Combine(recentsFolder, fileName);

                // The saved chat name becomes the conversation title used for auditing
                agent.Title = name;
                agent.SaveToFile(filePath, infos);

                // Prune: keep only the most-recent maxRecents files
                var files = Directory.GetFiles(recentsFolder, "*" + AgentFolders.FileExt)
                                     .Select(f => new FileInfo(f))
                                     .OrderByDescending(f => f.LastWriteTime)
                                     .ToList();
                for (int i = maxRecents; i < files.Count; i++)
                    files[i].Delete();

                return Json(new { fileName = Path.GetFileNameWithoutExtension(fileName), name = name });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns the list of saved chat sessions from _Agents/{GUID}/Recents and
        /// _Agents/{GUID}/Favorites for the current user and currently active agent.
        /// </summary>
        public ActionResult SAIGetAgentChats(string sessionId)
        {
            writeDebug("SAIGetAgentChats");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();

                List<ChatSessionInfo> ReadFolder(string subFolder, bool isFavorite)
                {
                    var folder = GetAgentSubFolder(subFolder);
                    return Directory.GetFiles(folder, "*" + AgentFolders.FileExt)
                        .Select(f => new FileInfo(f))
                        .OrderByDescending(f => f.LastWriteTime)
                        .Select(fi =>
                        {
                            try
                            {
                                var raw = System.IO.File.ReadAllText(fi.FullName, System.Text.Encoding.UTF8);
                                var session = JsonConvert.DeserializeObject<ChatSessionFile>(raw);
                                var info = new ChatSessionInfo
                                {
                                    FileName = Path.GetFileNameWithoutExtension(fi.Name),
                                    Name = session?.GetInfo("Name") ?? Path.GetFileNameWithoutExtension(fi.Name),
                                    Type = session?.GetInfo("Type") ?? string.Empty,
                                    Description = session?.GetInfo("Description") ?? string.Empty,
                                    Instance = session?.GetInfo("Instance") ?? string.Empty,
                                    IsFavorite = isFavorite,
                                    LastModified = fi.LastWriteTime.ToString("G", Repository.CultureInfo)
                                };
                                return info;
                            }
                            catch { return null; }
                        })
                        .Where(i => i != null)
                        .ToList();
                }

                var recents = ReadFolder(AgentFolders.Recents, false);
                var favorites = ReadFolder(AgentFolders.Favorites, true);
                return Json(new
                {
                    recents = recents,
                    favorites = favorites
                });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Toggles the favorite status of a saved chat session.
        /// If the file is in Recents it is moved (copied) to Favorites, and vice-versa.
        /// The original file is removed after a successful copy.
        /// </summary>
        [ChangesData]
        public ActionResult SAIMarkAgentChatFavorite(string name, string sessionId)
        {
            writeDebug("SAIMarkAgentChatFavorite");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (string.IsNullOrWhiteSpace(name)) throw new Exception("name is required");

                var fileName = Helper.CleanFileName(name) + AgentFolders.FileExt;
                var recentsPath = Path.Combine(GetAgentSubFolder(AgentFolders.Recents), fileName);
                var favoritesPath = Path.Combine(GetAgentSubFolder(AgentFolders.Favorites), fileName);

                bool nowFavorite;
                if (System.IO.File.Exists(recentsPath))
                {
                    // Move to Favorites
                    System.IO.File.Copy(recentsPath, favoritesPath, overwrite: true);
                    System.IO.File.Delete(recentsPath);
                    nowFavorite = true;
                }
                else if (System.IO.File.Exists(favoritesPath))
                {
                    // Move back to Recents
                    System.IO.File.Copy(favoritesPath, recentsPath, overwrite: true);
                    System.IO.File.Delete(favoritesPath);
                    nowFavorite = false;
                }
                else
                {
                    throw new Exception($"Chat session '{name}' not found in Recents or Favorites.");
                }

                return Json(new
                {
                    isFavorite = nowFavorite,
                    Message = Translate(nowFavorite ? "Added to favorites" : "Removed from favorites")
                });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Loads a chat-session file and returns its raw <see cref="ChatSessionFile"/>
        /// so the client can replay the conversation history.
        /// </summary>
        [ChangesData]
        public ActionResult SAILoadAgentChat(string name, bool favorite, string sessionId)
        {
            writeDebug("SAILoadAgentChat");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (string.IsNullOrWhiteSpace(name)) throw new Exception("name is required");

                var subFolder = favorite ? AgentFolders.Favorites : AgentFolders.Recents;
                var filePath = Path.Combine(GetAgentSubFolder(subFolder),
                                             Helper.CleanFileName(name) + AgentFolders.FileExt);

                if (!System.IO.File.Exists(filePath))
                    throw new Exception($"Chat session '{name}' not found.");

                var raw = System.IO.File.ReadAllText(filePath, System.Text.Encoding.UTF8);
                var session = JsonConvert.DeserializeObject<ChatSessionFile>(raw)
                              ?? throw new Exception("Invalid json file.");

                // Restore the agent in the current session
                var agent = Agent;
                if (agent != null)
                {
                    agent.LoadFromSessionFile(session);
                    agent.Title = session.GetInfo("Name") ?? name;
                }

                return Json(session);
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Deletes a saved chat session from Recents or Favorites.
        /// </summary>
        [ChangesData]
        public ActionResult SAIDeleteAgentChat(string name, bool favorite, string sessionId)
        {
            writeDebug("SAIDeleteAgentChat");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (string.IsNullOrWhiteSpace(name)) throw new Exception("name is required");

                var subFolder = favorite ? AgentFolders.Favorites : AgentFolders.Recents;
                var filePath = Path.Combine(GetAgentSubFolder(subFolder),
                                            Helper.CleanFileName(name) + AgentFolders.FileExt);

                if (!System.IO.File.Exists(filePath))
                    throw new Exception($"Chat session '{name}' not found.");

                System.IO.File.Delete(filePath);

                return Json(new { deleted = true });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Renames a saved chat session within its current folder (Recents or Favorites).
        /// </summary>
        [ChangesData]
        public ActionResult SAIRenameAgentChat(string name, string newName, bool favorite, string sessionId)
        {
            writeDebug("SAIRenameAgentChat");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();
                if (string.IsNullOrWhiteSpace(name)) throw new Exception("name is required");
                if (string.IsNullOrWhiteSpace(newName)) throw new Exception("newName is required");

                var subFolder = favorite ? AgentFolders.Favorites : AgentFolders.Recents;
                var folder = GetAgentSubFolder(subFolder);
                var oldPath = Path.Combine(folder, Helper.CleanFileName(name) + AgentFolders.FileExt);
                var cleanNew = Helper.CleanFileName(newName);
                var newPath = Path.Combine(folder, cleanNew + AgentFolders.FileExt);

                if (!System.IO.File.Exists(oldPath))
                    throw new Exception($"Chat session '{name}' not found.");
                if (System.IO.File.Exists(newPath) && !string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"A chat session named '{newName}' already exists.");

                System.IO.File.Move(oldPath, newPath);

                return Json(new { fileName = cleanNew, name = newName });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        AIAgent Agent
        {
            get
            {
                var agent = getSessionValue(SessionAgent) as AIAgent;
                if (agent == null)
                {
                    // Use the user-selected agent GUID if set, otherwise fall back to the first available.
                    var selectedGuid = getSessionValue(SessionAgentConfiguration) as string;
                    var config = (!string.IsNullOrEmpty(selectedGuid))
                        ? WebUser.AgentConfigurations.FirstOrDefault(a => a.GUID == selectedGuid)
                        : null;
                    config = config ?? WebUser.DefaultAgentConfiguration;

                    if (config == null) throw new Exception("No agent configured for the user.");

                    agent = new AIAgent(config)
                    {
                        SecurityContext = WebUser,
                        ChatSuggestions = true
                    };
                    setSessionValue(SessionAgent, agent);
                }
                return agent;
            }
        }

        /// <summary>
        /// Returns the list of AI Agents available to the current user (from their security group AgentGUIDs),
        /// together with the currently selected agent GUID.
        /// </summary>
        public ActionResult SWIGetUserAgents(string sessionId)
        {
            writeDebug("SWIGetUserAgents");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();

                var configs = WebUser.AgentConfigurations;
                var selectedGuid = getSessionValue(SessionAgentConfiguration) as string
                    ?? WebUser.DefaultAgentConfiguration?.GUID;

                return Json(new
                {
                    agents = configs.Select(a => new { guid = a.GUID, name = Repository.RepositoryTranslate("AIAgentName", "*", a.Name), description = Repository.RepositoryTranslate("AIAgentDescription", "*", a.Description) }).ToList(),
                    selectedGuid = selectedGuid
                });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Selects an AI Agent for the current session by GUID.
        /// The GUID must belong to one of the agents allowed for the user.
        /// Clears the active session agent so the next request picks up the new configuration.
        /// </summary>
        [ChangesData]
        public ActionResult SWISelectAgent(string guid, string sessionId)
        {
            writeDebug("SWISelectAgent");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();

                var config = WebUser.AgentConfigurations.FirstOrDefault(a => a.GUID == guid);
                if (config == null) throw new Exception("Invalid or unauthorised agent GUID.");

                // Clear the cached agent instance so it is recreated with the new configuration.
                setSessionValue(SessionAgent, null);
                setSessionValue(SessionAgentConfiguration, guid);

                // Remember the selection across sessions in the user profile.
                if (WebUser.Profile.LastAgentGUID != guid)
                {
                    WebUser.Profile.LastAgentGUID = guid;
                    WebUser.SaveProfile();
                }

                return Json(new { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Remembers the AI Agent chat panel state (open/closed and width) in the user profile.
        /// </summary>
        [ChangesData]
        public ActionResult SWISetAIPanelState(bool open, int width, string sessionId)
        {
            writeDebug("SWISetAIPanelState");
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();

                if (width < 0) width = 0;
                if (WebUser.Profile.AIPanelOpen != open || WebUser.Profile.AIPanelWidth != width)
                {
                    WebUser.Profile.AIPanelOpen = open;
                    WebUser.Profile.AIPanelWidth = width;
                    WebUser.SaveProfile();
                }

                return Json(new { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }


        /// <summary>
        /// Sends a user message to the AI Agent and returns the AI response.
        /// An <see cref="AIAgent"/> instance is maintained in the session (keyed by
        /// <see cref="SessionAgent"/>) so that follow-up questions retain context.
        /// </summary>
        [ChangesData]
        public ActionResult SWIGetAIAgentResponse(string message, string sessionId)
        {
            writeDebug("SWIGetAIAgentResponse");
            AIAgent agent = null;
            var chatDuration = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                SetSessionId(sessionId);
                checkSWIAuthentication();

                if (string.IsNullOrEmpty(message)) throw new Exception("Error: message must be supplied");

                // Surface a clear message when no AI provider has been configured,
                // instead of a raw internal exception from the agent/provider resolution.
                if (Repository.AIConfiguration.AIProviders.Count == 0)
                    throw new Exception("No AI provider is defined. Please define an AI provider in the AI Configuration.");

                // Retrieve or initialise the per-session agent
                agent = Agent;

                // Register a fresh cancel flag so SWICancelAIAgentResponse can interrupt Chat()
                var cancelOp = new CancellationFlagOperation();
                _aiCancelTokens[SessionKey] = cancelOp;
                // Register a fresh progress queue so SWIGetAIAgentProgress can stream the steps
                var progressQueue = new ConcurrentQueue<string>();
                _aiProgress[SessionKey] = progressQueue;
                // Refresh the agent's culture from the user's session locale each request (the
                // agent is session-cached and the user can change language mid-conversation),
                // so the progress ("thinking") labels are translated in the current locale.
                agent.Culture = Repository?.CultureInfo?.TwoLetterISOLanguageName;
                agent.CostLimitReply = Translate("The AI budget is reached: the answer was interrupted.");
                agent.ContentFilterReply = Translate("This request was blocked by the content filter of the AI service, it cannot be answered. Rephrase it or ask another question.");
                string reply;
                try
                {
                    reply = agent.Chat(message, cancelOp, this, Startup.DebugMode ? this : null, progress: m => progressQueue.Enqueue(m));
                }
                finally
                {
                    _aiCancelTokens.TryRemove(SessionKey, out _);
                    _aiProgress.TryRemove(SessionKey, out _);
                }
                // Message refused by the limits of the user set by the Security Provider
                if (agent.LastChatRefusal != null) reply = Translate(agent.LastChatRefusal);

                // Audit the exchange (tokens, calls, duration); cancelled chats are included as tokens were spent
                Audit.LogAIChatAudit(WebUser, agent, null, (int)chatDuration.Elapsed.TotalSeconds);

                // Parse [EXECUTE_REPORT:path|name|outputGUID] tags out of the reply and
                // return them as structured actions so the UI can render clickable Execute
                // buttons. The outputGUID segment is optional (a plain report run omits it).
                //
                // The AI uses report_list display paths (e.g. "Reports\foo.srex",
                // "Personal\user\foo.srex"). SWExecuteReport expects the SWI format where
                // ReportsFolder is the implicit root, so the path must start with a
                // separator (e.g. "\foo.srex") or the personal prefix (":").
                //   "Reports\..."  → "\..."   (strip "Reports" prefix, keep leading sep)
                //   "Personal\..." → ":..."   (replace "Personal" with personal-root ":")
                //   ":..."         → as-is    (already personal SWI format)
                //   anything else  → "\..."   (model dropped the "Reports" prefix – treat
                //                              as relative to the Reports root)
                // The model also occasionally drops the ".srex" extension, so it is
                // restored when missing.
                // The tag is replaced by a marker (U+E000 index U+E001, on its own line) so the
                // panel draws the button where the AI wrote it, not below the whole answer
                // (see swi-ai.ts ReportActionMarker).
                var reportActions = new List<object>();
                var cleanedReply = Regex.Replace(reply ?? string.Empty,
                    @"\[EXECUTE_REPORT:([^\]\|]+)\|([^\]\|]+)(?:\|([^\]]*))?\]",
                    match =>
                    {
                        var rawPath = match.Groups[1].Value.Trim();
                        string swiPath;
                        if (rawPath.StartsWith("Reports\\") || rawPath.StartsWith("Reports/"))
                            swiPath = rawPath.Substring("Reports".Length);
                        else if (rawPath.StartsWith("Personal\\") || rawPath.StartsWith("Personal/"))
                            swiPath = ":" + rawPath.Substring("Personal".Length);
                        else if (rawPath.StartsWith(":"))
                            swiPath = rawPath; // already in personal SWI format
                        else
                            swiPath = (rawPath.StartsWith("\\") || rawPath.StartsWith("/")) ? rawPath : "\\" + rawPath;

                        if (!swiPath.EndsWith("." + Repository.SealReportFileExtension, StringComparison.OrdinalIgnoreCase))
                            swiPath += "." + Repository.SealReportFileExtension;

                        // The model may announce a report it never created (no create tool call):
                        // no button for a file that does not exist, a visible note instead.
                        var reportExists = false;
                        try { reportExists = !swiPath.Contains("..") && System.IO.File.Exists(WebUser.GetFullPath(swiPath)); } catch { }
                        if (!reportExists)
                        {
                            WebHelper.WriteLogEntryWeb(EventLogEntryType.Warning, $"AI agent: Execute button removed, report not found '{rawPath}'");
                            return "\r\n\r\n⚠ " + string.Format(Translate("The report '{0}' was not found: it has not been created or it was moved."), match.Groups[2].Value.Trim());
                        }

                        reportActions.Add(new
                        {
                            path = swiPath,
                            name = match.Groups[2].Value.Trim(),
                            outputGUID = match.Groups[3].Value.Trim()
                        });
                        return "\n\uE000" + (reportActions.Count - 1) + "\uE001\n";
                    });

                // Usage of the exchange for the chat panel display, as set on the agent (cost text null when no cost is configured,
                // the Security Provider may replace the cost of the AI provider by its own text, e.g. the amount billed)
                var usage = agent.LastChatUsage;
                var usageDisplay = agent.Configuration?.UsageDisplay ?? AIUsageDisplay.TokensAndCost;
                bool showTokens = usageDisplay == AIUsageDisplay.TokensAndCost || usageDisplay == AIUsageDisplay.Tokens;
                bool showCost = usageDisplay == AIUsageDisplay.TokensAndCost || usageDisplay == AIUsageDisplay.Cost;
                return Json(new
                {
                    response = cleanedReply.Trim(),
                    reportActions = reportActions.Count > 0 ? reportActions : null,
                    tokens = showTokens ? usage?.TotalTokens : null,
                    cost = showCost && usage != null ? WebUser.GetAICostText(agent.Configuration?.GetProviderConfiguration()?.GetCost(usage)) : null
                });
            }
            catch (Exception ex)
            {
                WebHelper.WriteWebException(ex, "SWIGetAIAgentResponse");
                Audit.LogAIChatAudit(WebUser, agent, ex.Message, (int)chatDuration.Elapsed.TotalSeconds);
                // The chat bubble renders plain text (HTML is escaped), so return the plain
                // exception message rather than getExceptionMessage()'s HTML (<br>, stack trace).
                return Json(new { response = "Error: " + ex.Message });
            }
        }

        /// <summary>
        /// Signals the in-progress AI chat call for this session to stop at the next safe
        /// iteration boundary (i.e. sets the <see cref="ICancelOperation.Cancel"/> flag that
        /// <see cref="AIAgent.Chat"/> checks between tool-call iterations).
        /// </summary>
        [ChangesData]
        public ActionResult SWICancelAIAgentResponse(string sessionId)
        {
            writeDebug("SWICancelAIAgentResponse");
            try
            {
                // Intentionally no checkSWIAuthentication() here: this action runs
                // concurrently with SWIGetAIAgentResponse on the same session, and
                // the underlying _sessions dictionary is not thread-safe. SessionKey only
                // reads from the ASP.NET Core cookie store, which is safe to call here.
                if (_aiCancelTokens.TryGetValue(SessionKey, out var cancelOp))
                    cancelOp.RequestCancel();

                return Json(new { });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns and clears the progress ("thinking") steps queued by the AI chat that is
        /// currently running for this session (skill loads, tool calls). The chat panel polls
        /// this while a request is in flight to show a live, collapsible step list.
        /// </summary>
        /// <remarks>
        /// Like <see cref="SWICancelAIAgentResponse"/> this runs concurrently with the in-progress
        /// <see cref="SWIGetAIAgentResponse"/> on the same session and intentionally skips
        /// <c>checkSWIAuthentication()</c> to avoid touching the non-thread-safe session store.
        /// </remarks>
        public ActionResult SWIGetAIAgentProgress(string sessionId)
        {
            try
            {
                var messages = new List<string>();
                if (_aiProgress.TryGetValue(SessionKey, out var queue))
                    while (queue.TryDequeue(out var m)) messages.Add(m);
                return Json(new { messages = messages });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns the version of the Seal Web Interface and the version of the Seal Library.
        /// </summary>
        public ActionResult SWIGetVersions()
        {
            writeDebug("SWIGetVersions");
            try
            {
                //Product information of the configuration (e.g. a rebranded site), otherwise the license information
                var info = (Repository ?? Repository.Instance).Configuration.WebProductInformation;
                if (string.IsNullOrWhiteSpace(info)) info = string.IsNullOrEmpty(Repository.Instance.LicenseText) ? "MIT License\r\nhttps://github.com/ariacom/Seal-Report" : Repository.Instance.LicenseText;
                return Json(new
                {
                    SRVersion = Repository.ProductVersion,
                    SRAdditionalVersion = Repository.ProductAdditionalInfo,
                    Info = info.TrimEnd()
                });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        // Explicit interface implementation: not public, so not a routable MVC action
        void ReportExecutionLog.LogMessage(string message, params object[] args)
        {
            WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, message);
        }
    }
}

