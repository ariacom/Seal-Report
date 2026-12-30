using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using Seal.Model;
using System.Linq;
using System.Threading.Tasks;
using Seal.Helpers;
using System.IO;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using System.Security.Principal;
using System.Text;
using System.Diagnostics;
using Microsoft.Extensions.Options;
using SealWebServer.Models.Configuration;
using Seal.AI;

namespace SealWebServer.Controllers
{
    public partial class HomeController
    {
        private readonly string SessionIdKey = "SessionIdKey";
        public Authentication AuthenticationConfig { get; set; }

        private readonly IWebHostEnvironment _env;

        public HomeController(IWebHostEnvironment env, IOptions<Authentication> options)
        {
            _env = env;
            AuthenticationConfig = options.Value;
        }

        //Static sessions collection
        static Dictionary<string, Dictionary<string, object>> _sessions = new Dictionary<string, Dictionary<string, object>>();
        //Last request for a session to clear object after a timeout
        static Dictionary<string, DateTime> _sessionLastRequest = new Dictionary<string, DateTime>();

        string SessionKey
        {
            get
            {
                var key = HttpContext.Session.GetString(SessionIdKey);
                if (key == null)
                {
                    key = Guid.NewGuid().ToString();
                    HttpContext.Session.SetString(SessionIdKey, key);
                }
                return key;
            }
        }


        /// <summary>
        /// Uses the session given by the client (sessionId returned by SWILogin, e.g. for an application calling the Web Interface).
        /// Only a key issued by the server and still alive is accepted: a value chosen by the client never creates a session (session fixation).
        /// The session is ignored if the request comes from another web site not declared in 'AllowedOrigins': a link would attach the browser of the user to the session of someone else.
        /// </summary>
        void SetSessionId(string sessionId)
        {
            if (!string.IsNullOrEmpty(sessionId) && RequestOrigin.IsSessionAllowed(Request, RequestOrigin.AllowedOrigins))
            {
                ClearSessions();
                bool exists;
                lock (_sessions)
                {
                    exists = _sessions.ContainsKey(sessionId);
                }
                if (exists) HttpContext.Session.SetString(SessionIdKey, sessionId);
            }
        }

        /// <summary>
        /// True if the key has been issued by the server and is still alive
        /// </summary>
        internal static bool IsCurrentSession(string sessionId)
        {
            if (string.IsNullOrEmpty(sessionId)) return false;
            lock (_sessions)
            {
                return _sessions.ContainsKey(sessionId);
            }
        }

        /// <summary>
        /// Issues a new session key after a successful authentication and drops the previous one: a key known before the login cannot be used afterwards (session fixation).
        /// The values of the session (repository, user, navigation) are kept.
        /// </summary>
        void renewSessionKey()
        {
            var oldKey = HttpContext.Session.GetString(SessionIdKey);
            var newKey = Guid.NewGuid().ToString();
            lock (_sessions)
            {
                Dictionary<string, object> values = null;
                if (oldKey != null && _sessions.TryGetValue(oldKey, out values)) _sessions.Remove(oldKey);
                _sessions[newKey] = values ?? new Dictionary<string, object>();
            }
            lock (_sessionLastRequest)
            {
                if (oldKey != null) _sessionLastRequest.Remove(oldKey);
                _sessionLastRequest[newKey] = DateTime.Now;
            }
            HttpContext.Session.SetString(SessionIdKey, newKey);
            var user = WebUser;
            if (user != null) user.SessionID = newKey;
            //Pending OAuth authorizations of the MCP server are bound to the session
            McpOAuth.ChangeSessionId(oldKey, newKey);
        }


        /// <summary>
        /// Removes the sessions without request since the timeout and logs out their users.
        /// The requests run in parallel: every access to _sessions (and to the values of a session) is done under lock (_sessions),
        /// every access to _sessionLastRequest under lock (_sessionLastRequest), the two locks are never nested.
        /// </summary>
        void ClearSessions()
        {
            try
            {
                List<string> keys;
                var limit = DateTime.Now.AddMinutes(-Startup.SessionTimeout);
                lock (_sessionLastRequest)
                {
                    keys = _sessionLastRequest.Where(i => i.Value < limit).Select(i => i.Key).ToList();
                    foreach (var key in keys) _sessionLastRequest.Remove(key);
                }

                var users = new List<SecurityUser>();
                lock (_sessions)
                {
                    foreach (var key in keys)
                    {
                        if (_sessions.TryGetValue(key, out var values))
                        {
                            if (values.TryGetValue(SessionUser, out var user) && user is SecurityUser securityUser) users.Add(securityUser);
                            _sessions.Remove(key);
                        }
                    }
                }

                //Sessions are over: logout outside of the locks
                foreach (var user in users)
                {
                    try
                    {
                        user.Logout();
                    }
                    catch (Exception ex)
                    {
                        Helper.WriteLogException("ClearSessions", ex);
                    }
                }
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("ClearSessions", ex);
            }
        }

        void CheckSession()
        {
            var sessionKey = SessionKey;
            bool isNew = false;
            lock (_sessions)
            {
                if (!_sessions.ContainsKey(sessionKey))
                {
                    _sessions.Add(sessionKey, new Dictionary<string, object>());
                    isNew = true;
                }
            }
            lock (_sessionLastRequest)
            {
                _sessionLastRequest[sessionKey] = DateTime.Now;
            }
            //Clear old sessions
            if (isNew) ClearSessions();
        }

        /// <summary>
        /// Values of the current session, created if the session was removed between CheckSession and the call. Must be called under lock (_sessions).
        /// </summary>
        Dictionary<string, object> currentSessionValues(string sessionKey)
        {
            if (!_sessions.TryGetValue(sessionKey, out var values))
            {
                values = new Dictionary<string, object>();
                _sessions[sessionKey] = values;
            }
            return values;
        }

        void setSessionValue(string key, object value)
        {
            CheckSession();
            var sessionKey = SessionKey;
            lock (_sessions)
            {
                currentSessionValues(sessionKey)[key] = value;
            }
        }

        void clearSessionValue(string key)
        {
            CheckSession();
            var sessionKey = SessionKey;
            lock (_sessions)
            {
                if (_sessions.TryGetValue(sessionKey, out var values)) values.Remove(key);
            }
        }

        object getSessionValue(string key)
        {
            CheckSession();
            var sessionKey = SessionKey;
            lock (_sessions)
            {
                return _sessions.TryGetValue(sessionKey, out var values) && values.TryGetValue(key, out var value) ? value : null;
            }
        }

        private string getCookie(string name)
        {
            string result = "";
            if (Request.Cookies[name] != null)
            {
                result = Request.Cookies[name];
            }
            return result;
        }
        private void setCookie(string name, string value)
        {
            var options = new CookieOptions() { Expires = DateTime.Now.AddYears(2), HttpOnly = true, Secure = Request.IsHttps };
            Response.Cookies.Append(name, value == null ? "" : value, options);
        }

        private ActionResult getFileResult(string path, Report report)
        {
            FileContentResult result;
            var bytes = System.IO.File.ReadAllBytes(path);
            if (Path.GetExtension(path) == ".htm" || Path.GetExtension(path) == ".html")
            {
                result = File(bytes, "text/html");
            }
            else
            {
                result = File(bytes, "application/force-download", path);
                if (report != null) result.FileDownloadName = Helper.CleanFileName(report.DisplayNameEx + Path.GetExtension(path));
                else result.FileDownloadName = Path.GetFileName(path);
            }

            return result;
        }

        private string RequestUrl
        {
            get
            {
                return Request.Path.Value;
            }
        }

        public static string GetWebUrl(HttpRequest request, HttpResponse response)
        {
            var appPath = request.PathBase.Value; ;
            return appPath + (appPath.EndsWith("/") ? "" : "/");
        }

        private string WebRootPath
        {
            get
            {
                return _env.WebRootPath;
            }
        }

        private string getContextDetail(HttpRequest request, SecurityUser user)
        {
            var result = new StringBuilder("\r\n");
            try
            {
                if (user != null) result.AppendFormat("User: '{0}'; Groups: '{1}'; \r\n", user.Name, user.SecurityGroupsDisplay);
                if (request != null)
                {
                    result.AppendFormat("URL: '{0}'\r\n", request.Path.Value);
                    result.AppendFormat("Session: '{0}'\r\n", SessionKey);
                }
            }
            catch (Exception ex)
            {
                Helper.WriteLogException($"getContextDetail", ex);
            }
            return result.ToString();
        }

        void writeDebug(string message)
        {
            if (Startup.DebugMode)
            {
                Debug.WriteLine(message);
                WebHelper.WriteLogEntryWebDebug(message, getContextDetail(Request, WebUser));
            }
        }

    }
}
