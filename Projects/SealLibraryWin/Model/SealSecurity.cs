//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;
using System.Data;
using System.ComponentModel;
using System.IO;
using Microsoft.AspNetCore.Http;
using Seal.Helpers;
using System.Xml;
#if WINDOWS
using System.Drawing.Design;
using System.ComponentModel.Design;
using Seal.Forms;
using DynamicTypeDescriptor;
#endif


namespace Seal.Model
{
    /// <summary>
    /// SealSecurity defines all the repository security
    /// </summary>
#if WINDOWS
    [DefaultProperty("Groups")] //Otherwise the property grid selects the first property by name (AccountLinks)
#endif
    public class SealSecurity : RootEditor
    {
        /// <summary>
        /// Current file path
        /// </summary>
        [XmlIgnore]
        public string FilePath;

        /// <summary>
        /// Current repository
        /// </summary>
        [XmlIgnore]
        public Repository Repository;

#if WINDOWS
        #region Editor

        protected override void UpdateEditorAttributes()
        {
            if (_dctd != null)
            {
                //Disable all properties
                foreach (var property in Properties) property.SetIsBrowsable(false);
                //Then enable
                GetProperty("Groups").SetIsBrowsable(true);
                GetProperty("Logins").SetIsBrowsable(true);
                GetProperty("ProviderName").SetIsBrowsable(true);
                GetProperty("UseCustomScript").SetIsBrowsable(true);
                GetProperty("Script").SetIsBrowsable(true);
                GetProperty("EnableTwoFA").SetIsBrowsable(true);
                GetProperty("TwoFAGenerationScript").SetIsBrowsable(true);
                GetProperty("TwoFACheckScript").SetIsBrowsable(true);
                GetProperty("TwoFATrustDays").SetIsBrowsable(true);
                GetProperty("ClearTrustedBrowserSecret").SetIsBrowsable(true);
                GetProperty("EnableResetPassword").SetIsBrowsable(true);
                GetProperty("ResetPasswordScript").SetIsBrowsable(true);
                GetProperty("ResetPasswordScript2").SetIsBrowsable(true);
                GetProperty("EnableChangePassword").SetIsBrowsable(true);
                GetProperty("ChangePasswordScript").SetIsBrowsable(true);
                GetProperty("HideLoginPassword").SetIsBrowsable(true);
                GetProperty("AllowGuest").SetIsBrowsable(true);
                GetProperty("ProviderForScheduledOutputs").SetIsBrowsable(true);
                GetProperty("AccountLinks").SetIsBrowsable(true);
                GetProperty("ClearAccountLinkSecret").SetIsBrowsable(true);
                GetProperty("CurrentParameters").SetIsBrowsable(true);
                GetProperty("Error").SetIsBrowsable(true);
                GetProperty("TestUserName").SetIsBrowsable(true);
                GetProperty("TestPassword").SetIsBrowsable(true);
                GetProperty("TestCurrentWindowsUser").SetIsBrowsable(true);
                GetProperty("HelperSimulateLogin").SetIsBrowsable(true);


                TypeDescriptor.Refresh(this);
            }
        }

        #endregion

#endif
        string _providerName;
        /// <summary>
        /// The security provider used for the authentication
        /// </summary>
#if WINDOWS
        [DisplayName("Security Provider"), Description("The security provider used for the authentication. Security providers are defined in the repository Security\\Providers folder."), Category("Security Provider Definition"), Id(2, 1)]
        [TypeConverter(typeof(SecurityProviderConverter))]
#endif
        public string ProviderName
        {
            get { return _providerName; }
            set
            {
                _providerName = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// The script executed to login and find the security group used to published reports
        /// </summary>
#if WINDOWS
        [Category("Security Provider Definition"), DisplayName("Provider Security Script"), Description("The script executed to login and find the security group used to published reports."), Id(4, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [XmlIgnore]
        [SealCode(ReportCodeLevel.Scripts)]
        public string ProviderScript
        {
            get { return Provider.Script; }
        }

        bool _useCustomScript = false;
        /// <summary>
        /// If true, a custom script can be used for the authentication process
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Use custom Security Script"), Description("If true, a custom script can be used for the authentication process."), Id(2, 2)]
        [DefaultValue(false)]
#endif
        public bool UseCustomScript
        {
            get { return _useCustomScript; }
            set
            {
                _useCustomScript = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// The script executed to login and find the security group used to published reports. If the script is empty, the publication is done using the first security group defined.
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Custom Security Script"), Description("The script executed to login and find the security group used to published reports. If the script is empty, the publication is done using the first security group defined."), Id(3, 2)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string Script { get; set; }

        /// <summary>
        /// If true, the Two-Factor Authentication is enabled: after the login, a security code is sent to the user (by default by email using the notification email device) and checked in the login page.
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Enable Two-Factor Authentication"), Description("If true, the Two-Factor Authentication is enabled: after the login, a security code is sent to the user (by default by email using the notification email device) and checked in the login page."), Id(4, 2)]
        [DefaultValue(false)]
#endif
        public bool EnableTwoFA { get; set; } = false;

        /// <summary>
        /// If the Two-Factor Authentication is enabled and the script is not empty, the script is executed to generate and send the security code (otherwise the default implementation is used: the code is sent by email using the notification email device).
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Two-Factor Authentication Generation Script"), Description("If the Two-Factor Authentication is enabled and the script is not empty, the script is executed to generate and send the security code (otherwise the default implementation is used: the code is sent by email using the notification email device)."), Id(5, 2)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string TwoFAGenerationScript { get; set; }

        /// <summary>
        /// If the Two-Factor Authentication is enabled and the script is not empty, the script is executed to check the security code and validate the Two-Factor Authentication (otherwise the default implementation is used).
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Two-Factor Authentication Check Script"), Description("If the Two-Factor Authentication is enabled and the script is not empty, the script is executed to check the security code and validate the Two-Factor Authentication (otherwise the default implementation is used)."), Id(6, 2)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string TwoFACheckScript { get; set; }

        /// <summary>
        /// If greater than 0 and a trusted browser secret is set, the security code page proposes to trust the browser for this number of days: the browser then skips the security code (the password is still required)
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Two-Factor Authentication: days of a trusted browser"), Description("If greater than 0 and a trusted browser secret is set, the security code page proposes to trust the browser for this number of days: the browser then skips the security code, the password is still required. The browser keeps a cookie signed with the secret, holding the user name and the expiration date: changing the secret forgets all the trusted browsers."), Id(6, 2)]
        [DefaultValue(0)]
#endif
        public int TwoFATrustDays { get; set; } = 0;

        /// <summary>
        /// The secret of the cookie of the trusted browsers (encrypted)
        /// </summary>
        public string TrustedBrowserSecret { get; set; }

        /// <summary>
        /// Name of the key used to encrypt the secret of the trusted browsers
        /// </summary>
        public const string TrustedBrowserSecretKeyName = "Security Trusted Browser Secret";

        /// <summary>
        /// Default value of the key used to encrypt the secret of the trusted browsers
        /// </summary>
        public const string TrustedBrowserSecretKeyValue = "Hq3,vT9(zB!m_Lx7Wd)eK2+pYs0";

        /// <summary>
        /// Name of the cookie of a trusted browser
        /// </summary>
        public const string TrustedBrowserCookieName = "SealTrustedBrowser";

        /// <summary>
        /// Secret used to sign the cookie of the trusted browsers (HMAC-SHA256). Changing it forgets all the trusted browsers.
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Two-Factor Authentication: trusted browser secret"), Description("Secret used to sign the cookie of the trusted browsers (HMAC-SHA256), at least 16 characters. Changing it forgets all the trusted browsers."), PasswordPropertyText(true), Id(6, 2)]
#endif
        [XmlIgnore]
        public string ClearTrustedBrowserSecret
        {
            get
            {
                try
                {
                    return Repository.DecryptValue(TrustedBrowserSecret, TrustedBrowserSecretKeyName);
                }
                catch (Exception ex)
                {
                    Helper.WriteLogException("Error during trusted browser secret decryption", ex);
                    return TrustedBrowserSecret;
                }
            }
            set
            {
                try
                {
                    TrustedBrowserSecret = Repository.EncryptValue(value, TrustedBrowserSecretKeyName);
                }
                catch (Exception ex)
                {
                    Helper.WriteLogException("Error during trusted browser secret encryption", ex);
                    //The clear value is never stored in the file
                    throw new Exception("Unable to encrypt the value: " + ex.Message, ex);
                }
            }
        }

        /// <summary>
        /// True if the Two-Factor Authentication is enabled and a browser can be trusted (days and secret set)
        /// </summary>
        [XmlIgnore]
        public bool TwoFATrustActive
        {
            get { return TwoFAActive && TwoFATrustDays > 0 && (ClearTrustedBrowserSecret?.Length ?? 0) >= 16; }
        }

        /// <summary>
        /// Value of the cookie of a trusted browser: base64url("tb1\n" + user name + "\n" + expiry in Unix seconds) + "." + base64url(HMAC-SHA256 of the payload with the secret)
        /// </summary>
        public static string GetTrustedBrowserToken(string userName, string secret, DateTime expiryUtc)
        {
            var payload = System.Text.Encoding.UTF8.GetBytes($"tb1\n{(userName ?? "").Trim()}\n{new DateTimeOffset(expiryUtc).ToUnixTimeSeconds()}");
            var signature = System.Security.Cryptography.HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret), payload);
            return Base64Url(payload) + "." + Base64Url(signature);
        }

        /// <summary>
        /// True if the token is a valid cookie of a trusted browser for the user: signature, expiration and user name (not case sensitive)
        /// </summary>
        public static bool IsTrustedBrowserToken(string token, string userName, string secret, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(userName)) return false;
            return ReadTrustedBrowserToken(token, secret, nowUtc, out var tokenUser, out _) && string.Equals(tokenUser, userName.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Checks the signature and the expiration of a token of a trusted browser and returns its user name and expiration date
        /// </summary>
        static bool ReadTrustedBrowserToken(string token, string secret, DateTime nowUtc, out string userName, out DateTime expiryUtc)
        {
            userName = null;
            expiryUtc = DateTime.MinValue;
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(secret)) return false;
            try
            {
                var parts = token.Split('.');
                if (parts.Length != 2) return false;
                var payload = FromBase64Url(parts[0]);
                var expected = System.Security.Cryptography.HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret), payload);
                if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected, FromBase64Url(parts[1]))) return false;
                var fields = System.Text.Encoding.UTF8.GetString(payload).Split('\n');
                if (fields.Length != 3 || fields[0] != "tb1" || string.IsNullOrWhiteSpace(fields[1])) return false;
                if (!long.TryParse(fields[2], out var expiry)) return false;
                expiryUtc = DateTimeOffset.FromUnixTimeSeconds(expiry).UtcDateTime;
                if (expiryUtc <= nowUtc) return false;
                userName = fields[1];
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Maximum number of users trusted by the same browser: the cookie keeps the most recent ones
        /// </summary>
        public const int TrustedBrowserMaxUsers = 5;

        /// <summary>
        /// Separator of the tokens in the cookie of a trusted browser (one token per user)
        /// </summary>
        public const char TrustedBrowserTokenSeparator = '~';

        /// <summary>
        /// True if the cookie of a trusted browser (one or several tokens) holds a valid token for the user
        /// </summary>
        public static bool IsTrustedBrowserCookie(string cookie, string userName, string secret, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(cookie)) return false;
            return cookie.Split(TrustedBrowserTokenSeparator).Any(i => IsTrustedBrowserToken(i, userName, secret, nowUtc));
        }

        /// <summary>
        /// New value of the cookie of a trusted browser once the user is trusted: the token of the user is added or replaced, the invalid or expired tokens are removed and only the last TrustedBrowserMaxUsers users are kept. Several users of the same browser are then trusted at the same time.
        /// </summary>
        public static string AddTrustedBrowserToken(string cookie, string userName, string secret, DateTime expiryUtc, DateTime nowUtc, out DateTime cookieExpiryUtc)
        {
            var tokens = new List<string>();
            cookieExpiryUtc = expiryUtc;
            foreach (var token in (cookie ?? "").Split(TrustedBrowserTokenSeparator))
            {
                if (!ReadTrustedBrowserToken(token, secret, nowUtc, out var tokenUser, out var tokenExpiry)) continue;
                if (string.Equals(tokenUser, (userName ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                tokens.Add(token);
                if (tokenExpiry > cookieExpiryUtc) cookieExpiryUtc = tokenExpiry;
            }
            tokens.Add(GetTrustedBrowserToken(userName, secret, expiryUtc));
            return string.Join(TrustedBrowserTokenSeparator, tokens.Skip(Math.Max(0, tokens.Count - TrustedBrowserMaxUsers)));
        }

        /// <summary>
        /// True if the cookie of a trusted browser holds a valid token for the user with the current configuration
        /// </summary>
        public bool IsTrustedBrowser(string cookie, string userName)
        {
            return TwoFATrustActive && IsTrustedBrowserCookie(cookie, userName, ClearTrustedBrowserSecret, DateTime.UtcNow);
        }

        static byte[] FromBase64Url(string value)
        {
            var s = value.Replace('-', '+').Replace('_', '/');
            return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4));
        }

        /// <summary>
        /// If true, the Reset Password feature is enabled: a link to reset the password is displayed in the login page. The reset link is sent by email, so a notification email device must be configured.
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Enable Reset Password"), Description("If true, the Reset Password feature is enabled: a link to reset the password is displayed in the login page. The reset link is sent by email, so a notification email device must be configured."), Id(7, 2)]
        [DefaultValue(false)]
#endif
        public bool EnableResetPassword { get; set; } = false;

        /// <summary>
        /// If the Reset Password feature is enabled and the script is not empty, the script is executed when a user requests a password reset (otherwise the default implementation is used: a reset link is sent by email using the notification email device).
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Reset Password Script (Init Reset)"), Description("If the Reset Password feature is enabled and the script is not empty, the script is executed when a user requests a password reset (otherwise the default implementation is used: a reset link is sent by email using the notification email device)."), Id(8, 2)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string ResetPasswordScript { get; set; }

        /// <summary>
        /// If the Reset Password feature is enabled and the script is not empty, the script is executed to perform the password reset (otherwise the default implementation is used).
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Reset Password Script2 (Apply Reset)"), Description("If the Reset Password feature is enabled and the script is not empty, the script is executed to perform the password reset (otherwise the default implementation is used)."), Id(9, 2)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string ResetPasswordScript2 { get; set; }

        /// <summary>
        /// If true, the Change Password feature is enabled for users having a login defined in the security file, and, with a Change Password Script, for the users authenticated by the Security Provider (the script checks the current password given in user.WebCurrentPassword).
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Enable Change Password"), Description("If true, the Change Password feature is enabled for users having a login defined in the security file, and, with a Change Password Script, for the users authenticated by the Security Provider (the script checks the current password given in user.WebCurrentPassword)."), Id(10, 2)]
        [DefaultValue(false)]
#endif
        public bool EnableChangePassword { get; set; } = false;

        /// <summary>
        /// If the Change Password feature is enabled and the script is not empty, the script is executed when a user changes his password (otherwise the default implementation is used).
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Change Password Script"), Description("If the Change Password feature is enabled and the script is not empty, the script is executed when a user changes his password (otherwise the default implementation is used)."), Id(11, 2)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string ChangePasswordScript { get; set; }

        /// <summary>
        /// If true, the user name and password fields are hidden in the login page of the Web Report Server (e.g. for the Integrated Windows authentication).
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Hide login user name and password"), Description("If true, the user name and password fields are hidden in the login page of the Web Report Server (e.g. for the Integrated Windows authentication)."), Id(12, 2)]
        [DefaultValue(false)]
#endif
        public bool HideLoginPassword { get; set; } = false;

        /// <summary>
        /// If true, a login without user name is a guest (user.IsGuest is true before the Security Provider script, which may change it or refuse the login): no profile, no schedules, a 'Login' button instead of 'Disconnect', and the login page of the Web Report Server shows a 'Continue without an account' link. The Web Report Server already tries a login without user name when a session starts.
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Allow access without account"), Description("If true, a login without user name is a guest (user.IsGuest is true before the Security Provider script, which may change it or refuse the login): no profile, no schedules, a 'Login' button instead of 'Disconnect', and the login page of the Web Report Server shows a 'Continue without an account' link. The Web Report Server already tries a login without user name when a session starts."), Id(15, 2)]
        [DefaultValue(false)]
#endif
        public bool AllowGuest { get; set; } = false;

        /// <summary>
        /// If true, the Security Provider script is executed for the scheduled outputs having a 'User name': the user is authenticated without password (user.ForSchedule is true) to get his groups, properties and data sources. If the authentication fails, the output is generated with the 'User name' and 'User groups' of the output.
        /// </summary>
#if WINDOWS
        [Category("Security Provider Configuration"), DisplayName("Execute the provider for scheduled outputs"), Description("If true, the Security Provider script is executed for the scheduled outputs having a 'User name': the user is authenticated without password (user.ForSchedule is true) to get his groups, properties and data sources. If the authentication fails, the output is generated with the 'User name' and 'User groups' of the output."), Id(13, 2)]
        [DefaultValue(false)]
#endif
        public bool ProviderForScheduledOutputs { get; set; } = false;

        /// <summary>
        /// Links to an application that manages the accounts (sign-up, account, team...), one per line: 'label|url|location' or 'label|url|location|groups'. The location is 'login' (below the login form) or 'profile' (in the profile dialog, for the members of the groups separated by ';' if any).
        /// </summary>
#if WINDOWS
        [Category("Account links"), DisplayName("Account links"), Description("Links to an application that manages the accounts (sign-up, account, team...), one per line: 'label|url|location' or 'label|url|location|groups'. The location is 'login' (below the login form) or 'profile' (in the profile dialog, for the members of the groups separated by ';' if any)."), Id(1, 3)]
        [Editor(typeof(MultilineStringEditor), typeof(UITypeEditor))]
#endif
        public string AccountLinks { get; set; }

        /// <summary>
        /// The secret of the account links (encrypted)
        /// </summary>
        public string AccountLinkSecret { get; set; }

        /// <summary>
        /// Name of the key used to encrypt the secret of the account links
        /// </summary>
        public const string AccountLinkSecretKeyName = "Security Account Link Secret";

        /// <summary>
        /// Default value of the key used to encrypt the secret of the account links
        /// </summary>
        public const string AccountLinkSecretKeyValue = "w7!Kd)2pQ_sN9e(Lz+R4fT,yB0hX";

        /// <summary>
        /// If set, a 'profile' link opens the url with a 'ticket' parameter signed with this secret: the application checks it to open its session without login
        /// </summary>
#if WINDOWS
        [Category("Account links"), DisplayName("Account link secret"), Description("If set, a 'profile' link opens the url with a 'ticket' parameter signed with this secret (HMAC-SHA256): the application checks it to open its session without login. The ticket holds the user name and is valid 60 seconds."), PasswordPropertyText(true), Id(2, 3)]
#endif
        [XmlIgnore]
        public string ClearAccountLinkSecret
        {
            get
            {
                try
                {
                    return Repository.DecryptValue(AccountLinkSecret, AccountLinkSecretKeyName);
                }
                catch (Exception ex)
                {
                    Helper.WriteLogException("Error during account link secret decryption", ex);
                    return AccountLinkSecret;
                }
            }
            set
            {
                try
                {
                    AccountLinkSecret = Repository.EncryptValue(value, AccountLinkSecretKeyName);
                }
                catch (Exception ex)
                {
                    Helper.WriteLogException("Error during account link secret encryption", ex);
                    //The clear value is never stored in the file
                    throw new Exception("Unable to encrypt the value: " + ex.Message, ex);
                }
            }
        }

        /// <summary>
        /// The account links of a location ('login' or 'profile'), with their index in AccountLinks. For 'profile', only the links allowed to the user.
        /// </summary>
        public List<(int Index, string Label, string Url)> GetAccountLinks(string location, SecurityUser user = null)
        {
            var result = new List<(int, string, string)>();
            if (string.IsNullOrEmpty(AccountLinks)) return result;
            var lines = AccountLinks.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var parts = lines[i].Split('|');
                if (parts.Length < 3 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1])) continue;
                if (!string.Equals(parts[2].Trim(), location, StringComparison.OrdinalIgnoreCase)) continue;
                if (parts.Length > 3 && !string.IsNullOrWhiteSpace(parts[3]))
                {
                    var groups = parts[3].Split(';').Select(g => g.Trim()).Where(g => g.Length > 0);
                    if (user == null || !user.SecurityGroups.Exists(g => groups.Contains(g.Name))) continue;
                }
                result.Add((i, parts[0].Trim(), parts[1].Trim()));
            }
            return result;
        }

        /// <summary>
        /// The index of the account link of the profile to open for an address given to the Web Report Server (parameter 'account', e.g. the page of an accounts portal
        /// that asked for a login): the link having this url, otherwise the first link of the same site (scheme, host and port). -1 if no link allowed to the user matches,
        /// and always for a guest: the address only selects a declared link, it can never redirect elsewhere.
        /// </summary>
        public int FindAccountLink(string url, SecurityUser user)
        {
            if (string.IsNullOrWhiteSpace(url) || user == null || user.IsGuest || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var target)) return -1;
            var links = GetAccountLinks("profile", user);
            var exact = links.FirstOrDefault(i => string.Equals(i.Url.TrimEnd('/'), url.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
            if (exact.Url != null) return exact.Index;
            var site = links.FirstOrDefault(i => Uri.TryCreate(i.Url, UriKind.Absolute, out var link) && Uri.Compare(link, target, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0);
            return site.Url != null ? site.Index : -1;
        }

        /// <summary>
        /// The address of a declared account link (any location, any group) matching an address given to the Web Report Server (parameter 'account' of
        /// Home/AccountLogout, e.g. the page of an accounts portal after its logout): the address itself when it is on the site (scheme, host and port)
        /// of a declared link, null otherwise: it can never redirect to another site. Never a ticket.
        /// </summary>
        public string FindAccountLinkAddress(string url)
        {
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrEmpty(AccountLinks) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var target)) return null;
            if (target.Scheme != Uri.UriSchemeHttps && target.Scheme != Uri.UriSchemeHttp) return null;
            var site = AccountLinks.Replace("\r", "").Split('\n').Select(i => i.Split('|')).Where(i => i.Length >= 3 && !string.IsNullOrWhiteSpace(i[1]))
                .Any(i => Uri.TryCreate(i[1].Trim(), UriKind.Absolute, out var link) && Uri.Compare(link, target, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0);
            return site ? target.AbsoluteUri : null;
        }

        /// <summary>
        /// The url of the account link at the index, with a ticket for the user if a secret is set. Null if the link is not allowed to the user.
        /// </summary>
        public string GetAccountLinkUrl(int index, SecurityUser user)
        {
            var link = GetAccountLinks("profile", user).FirstOrDefault(i => i.Index == index);
            if (link.Url == null) return null;
            var secret = ClearAccountLinkSecret;
            if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(user.WebUserName)) return link.Url;
            return link.Url + (link.Url.Contains('?') ? "&" : "?") + "ticket=" + Uri.EscapeDataString(GetAccountTicket(user.WebUserName, secret, DateTime.UtcNow.AddSeconds(60)));
        }

        /// <summary>
        /// Ticket of an account link: base64url("v1\n" + user name + "\n" + expiry in Unix seconds + "\n" + nonce) + "." + base64url(HMAC-SHA256 of the payload with the secret)
        /// </summary>
        public static string GetAccountTicket(string userName, string secret, DateTime expiryUtc)
        {
            var payload = System.Text.Encoding.UTF8.GetBytes($"v1\n{userName}\n{new DateTimeOffset(expiryUtc).ToUnixTimeSeconds()}\n{Guid.NewGuid():N}");
            var signature = System.Security.Cryptography.HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret), payload);
            return Base64Url(payload) + "." + Base64Url(signature);
        }

        static string Base64Url(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>
        /// True if the Two-Factor Authentication is enabled
        /// </summary>
        [XmlIgnore]
        public bool TwoFAActive
        {
            get { return EnableTwoFA; }
        }

        /// <summary>
        /// Script executed to generate and send the security code: the custom script if defined, otherwise the default implementation
        /// </summary>
        [XmlIgnore]
        public string TwoFAGenerationScriptEffective
        {
            get { return !string.IsNullOrEmpty(TwoFAGenerationScript) ? TwoFAGenerationScript : DefaultTwoFAGenerationScript; }
        }

        /// <summary>
        /// Script executed to check the security code: the custom script if defined, otherwise the default implementation
        /// </summary>
        [XmlIgnore]
        public string TwoFACheckScriptEffective
        {
            get { return !string.IsNullOrEmpty(TwoFACheckScript) ? TwoFACheckScript : DefaultTwoFACheckScript; }
        }

        /// <summary>
        /// Default implementation used when TwoFAGenerationScript is empty: sends the security code by email using the notification email device
        /// </summary>
        public const string DefaultTwoFAGenerationScript = @"@{
    SecurityUser user = Model;

    //Generate the security code
    Random rnd = new Random();
    user.SecurityCode = rnd.Next(100000, 1000000).ToString();
    user.SecurityCodeGeneration = DateTime.Now;

    var message = user.Security.Repository.TranslateReport(""Please find your authentication code"");

    var from = """"; //Default of the device will be used
    var to = user.Login?.Email; //Destination email: could be got from database, LDAP, etc.
    if (string.IsNullOrEmpty(to)) {
        throw new Exception($""No Email Address for the user {user.WebUserName}."");
    }

    var subject = ""Seal Report"";
    var body = $""{message}: <br><b>{user.SecurityCode}</b>"";
    var isHtml = true;

    if (!user.Security.Repository.SendNotificationEmail(from, to, subject, isHtml, body)) {
        throw new Exception(""Unable to send email. Check that an Email Device is defined for notification. Restart the 'Server Manager' after changing the configuration."");
    }

    //Message displayed in the login page
    user.SecurityCodeMessage = user.Security.Repository.TranslateReport(""A security code has been sent by Email at"") + $"": {Helper.MaskEmail(to)}"";
}
";

        /// <summary>
        /// Default implementation used when TwoFACheckScript is empty: checks the security code (5 minutes validity, 3 tries)
        /// </summary>
        public const string DefaultTwoFACheckScript = @"@{
    SecurityUser user = Model;

    //Check that the code has been generated in the previous 5 minutes
    if (string.IsNullOrEmpty(user.SecurityCode) || user.SecurityCodeGeneration < DateTime.Now.AddMinutes(-5)) {
        user.SecurityCodeTries = -1; //Set it to -1 to re-force a login
    }
    else {
        user.SecurityCodeTries++;
        if (user.SecurityCode != user.WebSecurityCode)
        {
            if (user.SecurityCodeTries >= 3) user.SecurityCodeTries = -1; //Set it to -1 to re-force a login
            else throw new Exception(user.Security.Repository.TranslateWeb(""Invalid security code"")); //Allow a retry
        }
        else {
            user.SecurityCode = """"; //Check is ok
        }
    }
}
";

        /// <summary>
        /// True if the Reset Password feature is enabled
        /// </summary>
        [XmlIgnore]
        public bool ResetPasswordActive
        {
            get { return EnableResetPassword; }
        }

        /// <summary>
        /// Script executed when a user requests a password reset: the custom script if defined, otherwise the default implementation
        /// </summary>
        [XmlIgnore]
        public string ResetPasswordScriptEffective
        {
            get { return !string.IsNullOrEmpty(ResetPasswordScript) ? ResetPasswordScript : DefaultResetPasswordScript; }
        }

        /// <summary>
        /// Script executed to perform the password reset: the custom script if defined, otherwise the default implementation
        /// </summary>
        [XmlIgnore]
        public string ResetPasswordScript2Effective
        {
            get { return !string.IsNullOrEmpty(ResetPasswordScript2) ? ResetPasswordScript2 : DefaultResetPasswordScript2; }
        }

        /// <summary>
        /// Executes the script sending the reset link of a password. The request comes from a user who is not authenticated: the script runs with a new user, never with the user of the session.
        /// </summary>
        public void ExecuteResetPassword(string id, HttpRequest request)
        {
            var user = new SecurityUser(this) { WebUserName = id, Request = request };
            RazorHelper.CompileExecute(ResetPasswordScriptEffective, user);
        }

        /// <summary>
        /// Executes the script changing the password from a reset link. The script runs with a new user, never with the user of the session. Returns the name of the user set by the script.
        /// </summary>
        public string ExecuteResetPassword2(string guid, string token, string password, HttpRequest request)
        {
            var user = new SecurityUser(this) { WebUserName = guid, WebPassword = password, Token = token, Request = request };
            RazorHelper.CompileExecute(ResetPasswordScript2Effective, user);
            return user.WebUserName;
        }

        /// <summary>
        /// Default implementation used when ResetPasswordScript is empty: sends a reset link by email using the notification email device
        /// </summary>
        public const string DefaultResetPasswordScript = @"@using Newtonsoft.Json
@using System.Web
@{
    SecurityUser user = Model;
    var id = user.WebUserName;
    var request = user.Request;
    var repository = user.Security.Repository;
    var security = user.Security;

    //Implementation using Logins defined in the security
    var login = security.Logins.FirstOrDefault(i => i.Id == id);
    if (login == null && id.Contains(""@"")) login = security.Logins.FirstOrDefault(i => i.Email == id);

    if (login == null) throw new Exception($""No login found for '{id}'"");
    if (string.IsNullOrEmpty(login.Email)) throw new Exception($""No Email found for '{id}'"");

    //Generate Token for reset
    var guid = Guid.NewGuid().ToString();
    var vals = new List<string>
    {
        id,
        guid,
        JsonConvert.SerializeObject(DateTime.Now)
    };
    var token = HttpUtility.UrlEncode(CryptoHelper.EncryptWithRSAContainer(string.Join(""\r"", vals), ""Reset"" + guid, false));

    var url = $""{request.Scheme}://{request.Host}{request.PathBase}?guid={guid}&ptoken={token}"";
    var message = repository.TranslateWeb(""Please find your link to reset your password (Note that this link is valid 10 minutes):"");
    var from = """"; //Default of the device will be used
    var to = login.Email;
    var subject = ""Seal Report Password Reset"";
    var linkLabel = repository.TranslateWeb(""Reset link"");
    var body = $""{ message}: <br><b><a href='{url}'>{linkLabel}</a></b><br>"";

    if (!repository.SendNotificationEmail(from, to, subject, true, body)) throw new Exception(""Unable to send email for Reset Password."");
}
";

        /// <summary>
        /// Default implementation used when ResetPasswordScript2 is empty: checks the token and changes the password of the login
        /// </summary>
        public const string DefaultResetPasswordScript2 = @"@using Newtonsoft.Json
@{
    SecurityUser user = Model;
    var repository = user.Security.Repository;
    var security = user.Security;
    var guid = user.WebUserName;

    //Implementation using Logins defined in the security
    if (!Helper.IsPasswordComplex(user.WebPassword)) throw new Exception(repository.TranslateWeb(""Your password must contain at least 8 characters, including at least one uppercase letter, one number, and one special character (e.g., !@#$%^&*).""));

    var vals = CryptoHelper.DecryptWithRSAContainer(user.Token, ""Reset"" + guid, false).Split(""\r"");
    if (vals.Length != 3 || vals[1] != guid) throw new Exception(""Invalid token"");
    var generationDate = JsonConvert.DeserializeObject<DateTime>(vals[2]);
    //Check date
    if (DateTime.Now > generationDate.AddMinutes(10)) throw new Exception(""The token is not valid anymore."");

    var id = vals[0];
    user.WebUserName = id;
    var login = security.Logins.FirstOrDefault(i => i.Id == id);
    if (login == null && id.Contains(""@"")) login = security.Logins.FirstOrDefault(i => i.Email == id);

    if (login == null) throw new Exception(""Invalid login in token."");

    login.HashedPassword = user.WebPassword;
    security.SaveToFile();

    if (!string.IsNullOrEmpty(login.Email))
    {
        var message = repository.TranslateWeb(""Your password has been changed after a Reset."");
        var from = """"; //Default of the device will be used
        var to = login.Email;
        var subject = repository.TranslateWeb(""Seal Report Password Change"");
        var body = $""{message}<br>"";
        if (!repository.SendNotificationEmail(from, to, subject, true, body)) Audit.LogEventAudit(AuditType.EventError, ""Unable to send email for Change Password afer Reset."");
    }
}
";

        /// <summary>
        /// Current SecurityProvider
        /// </summary>
        public SecurityProvider Provider
        {
            get
            {
                var result = Providers.FirstOrDefault(i => i.Name == ProviderName);
                if (result == null) result = Providers.FirstOrDefault(i => i.Name == "No Security");
                if (result == null) result = Providers.FirstOrDefault();
                if (result == null) throw new Exception("Invalid configuration: No security providers available. Check your repository configuration...");
                _providerName = result.Name;
                return result;
            }
        }


        List<SecurityProvider> _providers = null;
        /// <summary>
        /// List of SecurityProviders available in the repository
        /// </summary>
        [XmlIgnore]
        public List<SecurityProvider> Providers
        {
            get
            {
                if (_providers == null)
                {
                    _providers = SecurityProvider.LoadProviders(Repository.SecurityProvidersFolder);
                }
                return _providers;
            }
        }

        /// <summary>
        /// List of SecurityParameter used by the provider
        /// </summary>
        public List<SecurityParameter> Parameters { get; set; } = new List<SecurityParameter>();
        /// <summary>
        /// Serialize Parameters only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeParameters() { return Parameters.Count > 0; }

        /// <summary>
        /// Parameter values used in the script
        /// </summary>
#if WINDOWS
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
        [Category("Security Provider Definition"), DisplayName("Parameters"), Description("Parameter values used in the script."), Id(3, 1)]
#endif
        [XmlIgnore]
        public List<SecurityParameter> CurrentParameters
        {
            get
            {
                //Copy existing parameter values
                for (int i = 0; i < Parameters.Count; i++)
                {
                    var param = Parameters[i];
                    var paramProvider = Provider.Parameters.FirstOrDefault(j => j.Name == param.Name);
                    if (paramProvider != null) paramProvider.Value = param.Value;
                }
                //Then use the parameters of the provider
                Parameters.AddRange(Provider.Parameters.Where(i => !Parameters.Exists(j => j.Name == i.Name)));
                return Provider.Parameters;
            }
            set { Parameters = value; }
        }

        /// <summary>
        /// The groups defines how are published folders and reports in the Web Report Server. At least one group must exist.
        /// </summary>
#if WINDOWS
        [Category("Groups and logins"), DisplayName("Security Groups"), Description("The groups defines how are published folders and reports in the Web Report Server. At least one group must exist."), Id(1, 1)]
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
#endif
        public List<SecurityGroup> Groups { get; set; } = new List<SecurityGroup>();
        /// <summary>
        /// Serialize Groups only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeGroups() { return Groups.Count > 0; }

        /// <summary>
        /// The groups defines how are published folders and reports in the Web Report Server. At least one group must exist.
        /// </summary>
#if WINDOWS
        [Category("Groups and logins"), DisplayName("Security Logins"), Description("The logins defined in the security. Depending on the Security Provider defined, logins may be used during the authentication process. This is the case for the 'Basic Autentication' Security provider"), Id(2, 1)]
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
#endif
        public List<SecurityLogin> Logins { get; set; } = new List<SecurityLogin>();
        /// <summary>
        /// Serialize Logins only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeLogins() { return Logins.Count > 0; }

        /// <summary>
        /// Returns a SecurityFolder from a given name
        /// </summary>
        public SecurityFolder FindSecurityFolder(List<SecurityGroup> groups, string folder)
        {
            SecurityFolder result = null;
            //The paths of the security are written with '\' (Security.xml edited on Windows): compared with the separator of the OS,
            //otherwise on Linux no folder matches '/System' and every folder takes the rights of the root folder
            folder = FileHelper.ConvertOSFilePath(folder);
            //Windows file names ignore the case: '\system' is the folder '\System' and must take its rights, not the ones of the root
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            //Weight of the group that provided the current tree view icon (to break ties when several groups define the folder)
            int iconWeight = int.MinValue;
            foreach (var group in groups)
            {
                string folderRoot = folder;
                SecurityFolder current = null;
                while (current == null && !string.IsNullOrEmpty(folderRoot))
                {
                    current = group.Folders.FirstOrDefault(i => string.Equals(FileHelper.ConvertOSFilePath(i.Path), folderRoot, comparison));
                    folderRoot = Path.GetDirectoryName(folderRoot);
                }
                if (current != null && !string.Equals(FileHelper.ConvertOSFilePath(current.Path), folder, comparison) && !current.UseSubFolders)
                {
                    //cannot use this parent
                    current = null;
                }

                if (current != null)
                {
                    if (result != null)
                    {
                        //Merge the groupFolder find in this group with the current result
                        //Highest right is applied..
                        result.FolderRight = (FolderRight)Math.Max((int)result.FolderRight, (int)current.FolderRight);
                        result.AllowReportDownload = result.AllowReportDownload || current.AllowReportDownload;
                        result.AllowUpload = result.AllowUpload || current.AllowUpload;
                        result.ExpandSubFolders = result.ExpandSubFolders || current.ExpandSubFolders;
                        result.ManageFolder = result.ManageFolder && current.ManageFolder;
                    }
                    else
                    {
                        result = (SecurityFolder)Helper.Clone(current);
                        result.Icon = null;
                    }

                    //The tree view icon is the one set on the folder by the group having the highest weight.
                    //It applies only to the folder where it is explicitly defined; sub-folders inherited via
                    //UseSubFolders keep the default icon.
                    bool isExact = string.Equals(FileHelper.ConvertOSFilePath(current.Path), folder, comparison);
                    if (isExact && !string.IsNullOrEmpty(current.Icon) && group.Weight > iconWeight)
                    {
                        result.Icon = current.Icon;
                        iconWeight = group.Weight;
                    }

                    //set IsDefined flag
                    if (isExact) result.IsDefined = true;
                }
            }
            return result;
        }

        /// <summary>
        /// True if a group of the security, or one of the other groups given (e.g. the groups of a user added by a Security Provider), defines the rights of the folder or of one of its sub-folders. Always false for a personal folder.
        /// </summary>
        public bool HasFolderDefinedIn(SWIFolder folder, IEnumerable<SecurityGroup> otherGroups = null)
        {
            if (folder.IsPersonal) return false;
            var separator = Path.DirectorySeparatorChar.ToString();
            var path = SecurityRepositoryFolder.Normalize(folder.FinalPath);
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var root = path == separator ? path : path + separator;
            var groups = Groups.Concat(otherGroups ?? new List<SecurityGroup>());
            var paths = folder.IsRepository ? groups.SelectMany(i => i.RepositoryFolders).Select(i => i.Path) : groups.SelectMany(i => i.Folders).Select(i => i.Path);
            return paths.Select(SecurityRepositoryFolder.Normalize).Any(i => string.Equals(i, path, comparison) || i.StartsWith(root, comparison));
        }

        /// <summary>
        /// Returns the SecurityRepositoryFolder applying to a given repository-relative path (normalized, leading separator,
        /// no Repository prefix), merging the rights of all matching groups. Folders pointing at or inside the 'Reports' tree
        /// are ignored (conflict with the Report Folders configuration). Returns null when no group grants a right.
        /// </summary>
        public SecurityRepositoryFolder FindRepositorySecurityFolder(List<SecurityGroup> groups, string finalPath)
        {
            finalPath = SecurityRepositoryFolder.Normalize(finalPath);
            if (SecurityRepositoryFolder.IsUnderReports(finalPath)) return null;

            SecurityRepositoryFolder result = null;
            int iconWeight = int.MinValue;
            foreach (var group in groups)
            {
                string folderRoot = finalPath;
                SecurityRepositoryFolder current = null;
                while (current == null && !string.IsNullOrEmpty(folderRoot))
                {
                    current = group.RepositoryFolders.FirstOrDefault(i => i.FolderRight != RepositoryFolderRight.None && SecurityRepositoryFolder.Normalize(i.Path) == folderRoot);
                    folderRoot = Path.GetDirectoryName(folderRoot);
                }
                if (current != null && SecurityRepositoryFolder.Normalize(current.Path) != finalPath && !current.UseSubFolders)
                {
                    //cannot use this parent
                    current = null;
                }

                if (current != null)
                {
                    bool isExact = SecurityRepositoryFolder.Normalize(current.Path) == finalPath;
                    if (result != null)
                    {
                        //Highest right is applied
                        result.FolderRight = (RepositoryFolderRight)Math.Max((int)result.FolderRight, (int)current.FolderRight);
                        result.AllowUpload = result.AllowUpload || current.AllowUpload;
                        result.ManageFolder = result.ManageFolder || current.ManageFolder;
                    }
                    else
                    {
                        result = (SecurityRepositoryFolder)Helper.Clone(current);
                        result.Icon = null;
                    }

                    //The tree view icon is the one set on the folder by the group having the highest weight (only where explicitly defined).
                    if (isExact && !string.IsNullOrEmpty(current.Icon) && group.Weight > iconWeight)
                    {
                        result.Icon = current.Icon;
                        iconWeight = group.Weight;
                    }

                    if (isExact) result.IsDefined = true;
                }
            }
            return result;
        }

        /// <summary>
        /// Returns the sub-report folder declared by a group for a folder relative to the 'SubReports' folder (normalized): the most specific path wins, null if the group does not declare it.
        /// </summary>
        public static SecuritySubReportFolder FindSubReportFolder(SecurityGroup group, string folder)
        {
            string folderRoot = folder;
            SecuritySubReportFolder current = null;
            while (current == null && !string.IsNullOrEmpty(folderRoot))
            {
                current = group.SubReportFolders.FirstOrDefault(i => SecurityRepositoryFolder.Normalize(i.Path) == folderRoot);
                folderRoot = Path.GetDirectoryName(folderRoot);
            }
            //Cannot use this parent
            if (current != null && SecurityRepositoryFolder.Normalize(current.Path) != folder && !current.UseSubFolders) current = null;
            return current;
        }

        /// <summary>
        /// True if the given groups can execute the sub-reports of a folder relative to the 'SubReports' folder.
        /// A folder is protected once a group of the security declares it: one of the given groups must then have the right Execute on it. A folder declared by no group can be executed.
        /// </summary>
        public bool CanExecuteSubReport(List<SecurityGroup> groups, string folder)
        {
            folder = SecurityRepositoryFolder.Normalize(folder);
            if (!Groups.Exists(i => FindSubReportFolder(i, folder) != null)) return true;
            return groups.Exists(i => FindSubReportFolder(i, folder)?.Execute == true);
        }

        /// <summary>
        /// Init security defaults and integrities
        /// </summary>
        public void InitSecurity()
        {
            //init at least a security group
            if (Groups.Count == 0)
            {
                SecurityGroup group = new SecurityGroup() { Name = "Default Group" };
                Groups.Add(group);
                group.Folders.Add(new SecurityFolder());
            }
            //Move to GUIDs if necessary (from version 8.4)
            bool save = false;
            foreach (var g in Groups.Where(i => string.IsNullOrEmpty(i.GUID)))
            {
                save = true;
                g.GUID = Helper.NewGUID();
                foreach (var l in Logins.Where(i => i.GroupNames.Contains(g.Name)))
                {
                    l.GroupNames.Remove(g.Name);
                    l.GroupIds.Add(g.GUID);
                }
            }
            foreach (var l in Logins.Where(i => string.IsNullOrEmpty(i.GUID)))
            {
                save = true;
                l.GUID = Helper.NewGUID();
            }
            //Remove deleted groups in logins
            foreach (var login in Logins)
            {
                login.GroupNames.Clear();
                login.GroupIds.RemoveAll(i => !Groups.Exists(j => j.GUID == i));
            }
            if (save) SaveToFile();
        }

        /// <summary>
        /// AI tools refusing to edit a data source without the right Edit on its folder (published with the Repository folders of the group)
        /// </summary>
        public static readonly string[] SourceEditTools = { "datasource_find_usage", "datasource_suggest_joins", "datasource_add_table", "datasource_add_column", "datasource_set_column", "datasource_manage_enum", "datasource_set_column_sql", "datasource_apply_join", "datasource_remove", "datasource_refresh_schema" };

        /// <summary>
        /// AI tools writing reports: they require the right Edit on a report folder or a personal folder for reports
        /// </summary>
        public static readonly string[] ReportWriteTools = { "report_create_from_sql", "report_create_from_xml", "report_patch_xml", "report_configure_output", "report_configure_view", "file_manage" };

        /// <summary>
        /// Repository folders that should never be published with the Repository folders of a group (configuration, passwords, personal folders of all the users)
        /// </summary>
        public static readonly string[] SensitiveRepositoryFolders = { "Security", "Settings", "SpecialFolders" };

        /// <summary>
        /// Checks the consistency of the security with the AI Agents, the data sources and the output devices: returns the list of warnings (empty if the security is consistent).
        /// The checks are done per group: a right given by another group of the user is not considered.
        /// </summary>
        public List<string> CheckConsistency()
        {
            var result = new List<string>();
            foreach (var group in Groups) result.AddRange(CheckGroupConsistency(group));
            return result;
        }

        /// <summary>
        /// Checks the consistency of a security group: AI Agents assigned whose tools will be refused, unknown agents, data sources or output devices, sensitive repository folders published.
        /// Each warning starts with the group name.
        /// </summary>
        public List<string> CheckGroupConsistency(SecurityGroup group)
        {
            var result = new List<string>();
            var repository = Repository ?? Repository.Instance;
            var prefix = $"Group '{group.Name}': ";
            var sep = Path.DirectorySeparatorChar.ToString();

            //Repository folders (Danger Zone)
            foreach (var folder in group.RepositoryFolders.Where(i => i.FolderRight != RepositoryFolderRight.None))
            {
                var path = SecurityRepositoryFolder.Normalize(folder.Path);
                if (SecurityRepositoryFolder.IsUnderReports(path))
                {
                    result.Add(prefix + $"the repository folder '{path}' is in the Reports folder and is ignored, use the Report folders instead.");
                }
                else if (path == sep || SensitiveRepositoryFolders.Any(i => path.Equals(sep + i, StringComparison.OrdinalIgnoreCase) || path.StartsWith(sep + i + sep, StringComparison.OrdinalIgnoreCase)))
                {
                    result.Add(prefix + $"the repository folder '{path}' is sensitive (configuration, passwords or personal folders of all the users) and should not be published.");
                }
            }

            //Sub-report folders
            foreach (var folder in group.SubReportFolders)
            {
                var path = SecurityRepositoryFolder.Normalize(folder.Path);
                if (!Directory.Exists(repository.SubReportsFolder + (path == sep ? "" : path)))
                {
                    result.Add(prefix + $"the sub-report folder '{path}' does not exist in the SubReports folder.");
                }
                else if (path == sep)
                {
                    result.Add(prefix + $"the sub-report folder '{path}' is declared: all the sub-reports are protected and can only be executed by the groups having the right Execute on their folder.");
                }
            }

            foreach (var guid in group.DataSourceGUIDs.Where(i => repository.FindSource(i) == null))
            {
                result.Add(prefix + $"the AI tools data source '{guid}' does not exist.");
            }
            foreach (var guid in group.OutputDeviceGUIDs.Where(i => !repository.Devices.Exists(j => j.GUID == i)))
            {
                result.Add(prefix + $"the AI tools output device '{guid}' does not exist.");
            }

            //AI Agents
            var canWriteReports = group.PersFolderRight == PersonalFolderRight.Reports || group.Folders.Exists(i => i.FolderRight == FolderRight.Edit);
            var sources = FindRepositorySecurityFolder(new List<SecurityGroup>() { group }, sep + "Sources");
            var canEditSources = sources != null && sources.FolderRight == RepositoryFolderRight.ReadWrite;
            foreach (var guid in group.AgentGUIDs)
            {
                var agent = repository.AIConfiguration.AIAgents.FirstOrDefault(i => i.GUID == guid);
                if (agent == null)
                {
                    result.Add(prefix + $"the AI agent '{guid}' does not exist.");
                    continue;
                }
                if (!agent.IsEnabled) continue;

                //Only the agents dedicated to a task are checked: the tools are assigned to the agent or are in all its skills.
                //An optional skill (e.g. 'manage-data-source' for the Report Designer) is simply refused without the right.
                var agentTools = agent.GetToolConfigurations().Select(i => i.Name).ToList();
                var skillTools = agent.GetSkillConfigurations().Select(i => i.GetToolConfigurations().Select(j => j.Name).ToList()).ToList();
                Func<string[], bool> isDedicated = (names) => agentTools.Exists(i => names.Contains(i)) || (skillTools.Count > 0 && skillTools.All(i => i.Exists(j => names.Contains(j))));
                if (!canEditSources && isDedicated(SourceEditTools))
                {
                    result.Add(prefix + $"the AI agent '{agent.Name}' edits the data sources but the group has no right 'Read and write' on the repository folder '\\Sources'.");
                }
                if (!canWriteReports && isDedicated(ReportWriteTools))
                {
                    result.Add(prefix + $"the AI agent '{agent.Name}' writes reports but the group has no report folder with the right Edit and no personal folder for reports.");
                }
                var level = group.ReportCodeLevel < agent.MaxReportCodeLevel ? group.ReportCodeLevel : agent.MaxReportCodeLevel;
                if (level < ReportCodeLevel.Sql && isDedicated(SourceEditTools))
                {
                    result.Add(prefix + $"the AI agent '{agent.Name}' edits the data sources but the report code level is '{level}' (at least 'Sql' is required).");
                }
                foreach (var skill in agent.GetSkillConfigurations().Where(i => i.GetToolConfigurations().Exists(j => j.Name == "report_create_from_sql")))
                {
                    if (level < ReportCodeLevel.Sql) result.Add(prefix + $"the skill '{skill.Name}' of the AI agent '{agent.Name}' creates reports from SQL but the report code level is '{level}' (at least 'Sql' is required): the agent will only create metadata reports.");
                }
            }
            return result;
        }

        /// <summary>
        /// Last modification date time
        /// </summary>
        [XmlIgnore]
        public DateTime LastModification;

        /// <summary>
        /// Load a SealSecurity from a file
        /// </summary>
        static public SealSecurity LoadFromFile(string path, bool ignoreException)
        {
            SealSecurity result = null;
            try
            {
                XmlSerializer serializer = new XmlSerializer(typeof(SealSecurity));
                using (XmlReader xr = XmlReader.Create(path))
                {
                    result = (SealSecurity)serializer.Deserialize(xr);
                }
                result.FilePath = path;
                result.LastModification = File.GetLastWriteTime(path);
                result.InitSecurity();
            }
            catch (Exception ex)
            {
                if (!ignoreException) throw new Exception(string.Format("Unable to read the security file '{0}'.\r\n{1}", path, ex.Message));
                result = new SealSecurity();
                result.InitSecurity();
            }
            return result;
        }


        /// <summary>
        /// Save to the current file
        /// </summary>
        public void SaveToFile()
        {
            SaveToFile(FilePath);
        }

        /// <summary>
        /// Save to a destination file path
        /// </summary>
        /// <param name="path"></param>
        public void SaveToFile(string path)
        {
            //Check last modification
            if (LastModification != DateTime.MinValue && File.Exists(path))
            {
                DateTime lastDateTime = File.GetLastWriteTime(path);
                if (LastModification != lastDateTime)
                {
                    throw new Exception("Unable to save the Security file. The file has been modified by another user.");
                }
            }
            Helper.Serialize(path, this);
            FilePath = path;
            LastModification = File.GetLastWriteTime(path);
        }

        /// <summary>
        /// Last error message
        /// </summary>
#if WINDOWS
        [Category("Helpers"), DisplayName("Error"), Description("Last error message."), Id(7, 11)]
        [EditorAttribute(typeof(ErrorUITypeEditor), typeof(UITypeEditor))]
#endif
        [XmlIgnore]
        public string Error
        {
            get
            {
                string result = "";
                foreach (var provider in Providers.Where(i => !string.IsNullOrEmpty(i.Error)))
                {
                    result += string.Format("{0}: {1}\r\n", provider.Name, provider.Error);
                }
                return result;
            }
        }

        /// <summary>
        /// Editor Helper: User name to test a login
        /// </summary>
#if WINDOWS
        [Category("Test a login"), DisplayName("User name for test"), Description("User name to test a login."), Id(8, 10)]
#endif
        [XmlIgnore]
        public string TestUserName { get; set; }

        /// <summary>
        /// Editor Helper: Password to test a login
        /// </summary>
#if WINDOWS
        [Category("Test a login"), PasswordPropertyText(true), DisplayName("Password for test"), Description("Password to test a login."), Id(9, 10)]
#endif
        [XmlIgnore]
        public string TestPassword { get; set; }

        /// <summary>
        /// Editor Helper: If true, the current user will be use as IPrincipal to test the Integrated Windows authentication
        /// </summary>
#if WINDOWS
        [Category("Test a login"), DisplayName("Use current Windows User to test authentication"), Description("If true, the current user will be use as IPrincipal to test the Integrated Windows authentication."), Id(11, 10)]
#endif
        [XmlIgnore]
        public bool TestCurrentWindowsUser { get; set; } = true;

        /// <summary>
        /// Editor Helper: Test a login using the test user name and password or the current windows user
        /// </summary>
#if WINDOWS
        [Category("Test a login"), DisplayName("Test a login"), Description("Test a login using the test user name and password or the current windows user."), Id(12, 10)]
        [Editor(typeof(HelperEditor), typeof(UITypeEditor))]
#endif
        public string HelperSimulateLogin
        {
            get { return "<Click to test a login>"; }
        }

        /// <summary>
        /// True if a parameter with a given name has a value
        /// </summary>
        public bool HasValue(string name)
        {
            return !string.IsNullOrEmpty(GetValue(name));
        }

        /// <summary>
        /// Parameter value of a given name
        /// </summary>
        public string GetValue(string name)
        {
            SecurityParameter parameter = CurrentParameters.FirstOrDefault(i => i.Name == name);
            return parameter == null ? "" : parameter.Value;
        }

        /// <summary>
        /// Parameter boolean value of a given name
        /// </summary>
        public bool GetBoolValue(string name)
        {
            SecurityParameter parameter = CurrentParameters.FirstOrDefault(i => i.Name == name);
            return parameter == null ? false : parameter.BoolValue;
        }

        /// <summary>
        /// Parameter numeric value of a given name
        /// </summary>
        public int GetNumericValue(string name)
        {
            SecurityParameter parameter = CurrentParameters.FirstOrDefault(i => i.Name == name);
            return parameter == null ? 0 : parameter.NumericValue;
        }

        /// <summary>
        /// Returns a parameter double value
        /// </summary>
        public double GetDoubleValue(string name)
        {
            Parameter parameter = Parameters.FirstOrDefault(i => i.Name == name);
            return parameter == null ? 0 : parameter.DoubleValue;
        }

        /// <summary>
        /// List of logged users
        /// </summary>
        static public List<SecurityUser> LoggedUsers = new List<SecurityUser>();

        /// <summary>
        /// Add a logged user
        /// </summary>
        static public void AddLoggedUsed(SecurityUser user)
        {
            lock (LoggedUsers)
            {
                if (!LoggedUsers.Contains(user)) LoggedUsers.Add(user);
            }
        }

        /// <summary>
        /// Remove a logged user
        /// </summary>
        static public void RemoveLoggedUsed(SecurityUser user)
        {
            lock (LoggedUsers)
            {
                if (LoggedUsers.Contains(user)) LoggedUsers.Remove(user);
            }
        }

        /// <summary>
        /// Number of authenticated logged users
        /// </summary>
        static public int AuthenticatedLoggedUserCount
        {
            get
            {
                lock (LoggedUsers)
                {
                    return LoggedUsers.Count(i => i.IsAuthenticated);
                }
            }
        }
    }
}
