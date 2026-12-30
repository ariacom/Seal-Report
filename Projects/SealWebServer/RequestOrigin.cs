//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;

namespace SealWebServer
{
    /// <summary>
    /// Origin of the requests: only the pages of the Web Report Server and of the web sites declared in 'AllowedOrigins' (appsettings.json) can call the Web Interface from a browser
    /// </summary>
    public static class RequestOrigin
    {
        /// <summary>
        /// Origins declared in the configuration (e.g. https://intranet.mycompany.com), none by default
        /// </summary>
        public static string[] AllowedOrigins = Array.Empty<string>();

        /// <summary>
        /// Returns the valid origins of a list: scheme, host and port, without path. The others (e.g. '*') are returned in invalid.
        /// </summary>
        public static string[] Parse(IEnumerable<string> origins, out string[] invalid)
        {
            var result = new List<string>();
            var refused = new List<string>();
            foreach (var origin in (origins ?? Array.Empty<string>()).Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()))
            {
                if (!origin.Contains('*') && Uri.TryCreate(origin, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.PathAndQuery == "/" && uri.Fragment == "" && uri.UserInfo == "")
                {
                    //As sent by the browsers: lower case, no default port
                    result.Add(uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant());
                }
                else refused.Add(origin);
            }
            invalid = refused.ToArray();
            return result.Distinct().ToArray();
        }

        /// <summary>
        /// True if the request comes from a page of the Web Report Server, from a declared web site, or not from a page (e.g. a script or an application, which has no cookie of the user).
        /// </summary>
        public static bool IsAllowed(HttpRequest request, IEnumerable<string> allowedOrigins)
        {
            var origin = request.Headers["Origin"].ToString();
            if (origin != "" && allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase)) return true;

            //Set by the browser itself (HTTPS or localhost), does not depend on a reverse proxy. 'none': address typed by the user
            var site = request.Headers["Sec-Fetch-Site"].ToString();
            if (site != "") return site == "same-origin" || site == "none";

            //HTTP or older browser: the origin is always sent with a POST
            if (origin == "") return true;
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false; //'null': isolated page
            //Name of the server only: a reverse proxy may change the port or the scheme
            if (string.Equals(uri.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase)) return true;
            //Name seen by the browser given by a reverse proxy: a page cannot set this header to another site without the authorization of CORS
            var forwarded = request.Headers["X-Forwarded-Host"].ToString().Split(',')[0].Trim();
            return forwarded != "" && string.Equals(uri.Host, new HostString(forwarded).Host, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// True if the request can choose its session (parameter sessionId): same rule as IsAllowed, and the links of a declared web site (a browser sends no origin when a link is followed, only the referer).
        /// </summary>
        public static bool IsSessionAllowed(HttpRequest request, IEnumerable<string> allowedOrigins)
        {
            if (IsAllowed(request, allowedOrigins)) return true;
            return request.Headers["Origin"].ToString() == "" && Uri.TryCreate(request.Headers["Referer"].ToString(), UriKind.Absolute, out var referer)
                && allowedOrigins.Contains(referer.GetLeftPart(UriPartial.Authority), StringComparer.OrdinalIgnoreCase);
        }
    }
}
