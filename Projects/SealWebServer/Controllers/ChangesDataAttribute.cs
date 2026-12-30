//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Seal.Model;

namespace SealWebServer.Controllers
{
    /// <summary>
    /// Action changing the data of the user or of the server: called by POST only, from a page of the Web Report Server, a declared web site (see <see cref="RequestOrigin"/>),
    /// or with the session id returned by SWILogin.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class ChangesDataAttribute : HttpMethodAttribute, IActionFilter
    {
        public ChangesDataAttribute() : base(new[] { "POST" }) { }

        public void OnActionExecuting(ActionExecutingContext context)
        {
            var request = context.HttpContext.Request;
            if (RequestOrigin.IsAllowed(request, RequestOrigin.AllowedOrigins)) return;
            if (context.ActionArguments.TryGetValue("sessionId", out var sessionId) && HomeController.IsCurrentSession(sessionId as string)) return;

            var origin = request.Headers["Origin"].ToString();
            WebHelper.WriteLogEntryWeb(EventLogEntryType.Warning, $"Request '{request.Path}' refused: it comes from the web site '{origin}', which is not declared in 'AllowedOrigins' (appsettings.json)");
            context.Result = new JsonResult(new { error = "Error: this request comes from another web site. Declare it in 'AllowedOrigins' of the Web Report Server configuration." }) { StatusCode = StatusCodes.Status403Forbidden };
        }

        public void OnActionExecuted(ActionExecutedContext context) { }
    }
}
