//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Seal.AI;
using Seal.Helpers;
using System;
using System.Collections.Generic;
using System.DirectoryServices.AccountManagement;
using System.IO;
using System.Linq;
using System.Security.Principal;
using Microsoft.AspNetCore.Http;

namespace Seal.Model
{
    /// <summary>
    /// A SecurityUser defines a logged user with all security objects
    /// </summary>
    public class SecurityUser
    {
        /// <summary>
        /// Name of the user
        /// </summary>
        public string Name = "";

        /// <summary>
        /// Security login if the authentication using Security Logins is used
        /// </summary>
        public SecurityLogin Login = null;

        /// <summary>
        /// Personal folder name
        /// </summary>
        public string PersonalFolderName = "";

        /// <summary>
        /// List of SecurityGroup of the users
        /// </summary>
        public List<SecurityGroup> SecurityGroups = new List<SecurityGroup>();

        /// <summary>
        /// Current SealSecurity
        /// </summary>
        public SealSecurity Security;

        /// <summary>
        /// Last error
        /// </summary>
        public string Error = "";

        /// <summary>
        /// Last warning
        /// </summary>
        public string Warning = "";

        /// <summary>
        /// Current list of SWIFolder of the user
        /// </summary>
        public List<SWIFolder> Folders = new List<SWIFolder>();

        /// <summary>
        /// Flat list of all SWIFolder of the user 
        /// </summary>
        public List<SWIFolder> AllFolders
        {
            get
            {
                var result = new List<SWIFolder>();
                foreach (var child in Folders)
                {
                    fillFolder(child, result);
                }
                return result;
            }
        }

        void fillFolder(SWIFolder folder, List<SWIFolder> folders)
        {
            folders.Add(folder);
            if (folder.folders != null)
            {
                foreach (var child in folder.folders)
                {
                    fillFolder(child, folders);
                }
            }
        }

        /// <summary>
        /// Returns the full physical path of a folder relative path.
        /// </summary>
        public string GetFullPath(string path)
        {
            path = FileHelper.ConvertOSFilePath(path);
            if (path.StartsWith(SWIFolder.GetPersonalRoot())) return addRelativePath(Security.Repository.GetPersonalFolder(this), path.Substring(1));
            else if (path.StartsWith(SWIFolder.GetRepositoryRoot())) return addRelativePath(Security.Repository.RepositoryPath, path.Substring(1));
            else return addRelativePath(Security.Repository.ReportsFolder, path);
        }

        //A separator is always set after the root folder: the result cannot be another folder starting with the same name
        static string addRelativePath(string root, string path)
        {
            return root + (path == "" || path[0] == Path.DirectorySeparatorChar ? "" : Path.DirectorySeparatorChar.ToString()) + path;
        }

        //True if the physical path is the folder or is located in the folder
        static bool isInFolder(string path, string folder)
        {
            folder = folder.TrimEnd(Path.DirectorySeparatorChar);
            return path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns the SWIFolder for a given relative path, applying the user's security rights.
        /// </summary>
        public SWIFolder GetFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new Exception("Error: path must be supplied");
            if (!IsAuthenticated) throw new Exception("Error: user is not authenticated");
            if (path.Contains("..\\") || path.Contains("../")) throw new Exception("Error: invalid path");
            path = FileHelper.ConvertOSFilePath(path);
            //A path written differently ('/./System', '//System', 'System.') would not match its security folder and would take the rights of a parent folder
            if (!SWIFolder.IsCanonicalPath(path)) throw new Exception("Error: invalid path");

            SWIFolder result = AllFolders.FirstOrDefault(i => i.path == path);
            if (result != null)
            {
                //Folder was already initialized
                result.SetFullPath(GetFullPath(path));
                return result;
            }

            result = new SWIFolder();
            result.path = path;
            //Same with the Windows short name of a folder ('CONFID~1')
            if (FileHelper.HasShortFolderName(GetFullPath(path.Substring(0, path.Length - result.FinalPath.Length)), result.FinalPath)) throw new Exception("Error: invalid path");
            result.right = 0;
            result.sql = ReportCodeLevel >= ReportCodeLevel.Sql;
            result.SetFullPath(GetFullPath(path));

            if (result.IsRepository)
            {
                //Repository folder (Danger Zone): published anywhere under the repository root, outside the Reports tree
                result.type = "repository";
                result.files = true; //repository folders manage files only (report files are listed as plain files, no execution)
                var leaf = Path.GetFileName(result.FinalPath.TrimEnd(Path.DirectorySeparatorChar));
                result.name = string.IsNullOrEmpty(leaf) ? Security.Repository.TranslateWeb("Repository") : leaf;
                result.fullname = Security.Repository.TranslateWeb("Repository") + result.FinalPath;
                SecurityRepositoryFolder repoFolder = FindRepositorySecurityFolder(result.FinalPath);
                if (repoFolder != null)
                {
                    //Manage sub-folders only when sub-folders are shown and the folder is writable
                    bool manageFolder = repoFolder.ManageFolder && repoFolder.FolderRight == RepositoryFolderRight.ReadWrite;
                    result.SetManageFlag(repoFolder.UseSubFolders, manageFolder, repoFolder.IsDefined);
                    result.expand = false;
                    //Map the simple repository right to the internal FolderRight used by the web file management
                    result.right = (int)(repoFolder.FolderRight == RepositoryFolderRight.ReadWrite ? FolderRight.Edit : FolderRight.Execute);
                    //Repository folders show reports as plain files, so only upload is configurable; files are always downloadable
                    result.upload = repoFolder.AllowUpload;
                    if (!string.IsNullOrEmpty(repoFolder.Icon)) result.icon = Parameter.GetFontAwesomeIcon(repoFolder.Icon);
                }
            }
            else if (result.IsPersonal)
            {
                //Personal
                if (PersonalFolderRight == PersonalFolderRight.None) throw new Exception("Error: this user has no personal folder");
                //Hidden system folders (agent chat sessions, web schedules) are managed by the server only
                if (Repository.IsPersonalSystemFolder(result.FinalPath.TrimStart('\\', '/').Split('\\', '/')[0])) throw new Exception("Error: invalid path");
                //Reports executed only: the right Execute on the folder refuses every change (creation, rename, move, upload, schedule, deletion)
                var executeOnly = PersonalFolderRight == PersonalFolderRight.Execute;
                result.SetManageFlag(true, !executeOnly, result.FinalPath == "");
                result.expand = false;
                string prefix = Security.Repository.GetPersonalFolderName(this);
                var folderLeafName = Path.GetFileName(result.FinalPath);
                if (string.Equals(folderLeafName, Repository.RecycleBinFolderName, Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    result.type = "bin";
                    //The recycle bin is a system folder: forbid creating sub-folders in it, as well as renaming or deleting it (manage = 0 = not user-managed)
                    result.manage = 0;
                }
                if (result.FinalPath == "") result.type = "personal";
                result.name = (result.FinalPath == "" ? prefix : (result.type == "bin" ? Security.Repository.TranslateWeb(Repository.RecycleBinFolderName) : folderLeafName));
                result.fullname = prefix + (result.FinalPath == "" ? Path.DirectorySeparatorChar.ToString() : "") + result.FinalPath;
                result.right = (int)(executeOnly ? FolderRight.Execute : FolderRight.Edit);
                result.files = (PersonalFolderRight == PersonalFolderRight.Files);
                //Personal folder download/upload is configured on the user's groups (both opt-in, disabled by default)
                result.reportdownload = PersonalFolderReportDownload;
                result.upload = PersonalFolderUpload && !executeOnly;
            }
            else
            {
                if (result.FinalPath == Path.DirectorySeparatorChar.ToString()) result.type = "reports";
                result.name = (result.FinalPath == Path.DirectorySeparatorChar.ToString() ? Security.Repository.TranslateWeb("Reports") : Security.Repository.TranslateFolderName(path));
                result.fullname = Security.Repository.TranslateWeb("Reports") + Security.Repository.TranslateFolderPath(result.FinalPath);
                SecurityFolder securityFolder = FindSecurityFolder(path);
                if (securityFolder != null)
                {
                    //Sub-folders are managed only with the right Edit (like the repository folders): with Execute or None, a guest could create, rename or delete folders
                    result.SetManageFlag(securityFolder.UseSubFolders, securityFolder.ManageFolder && securityFolder.FolderRight == FolderRight.Edit, securityFolder.IsDefined);
                    result.expand = securityFolder.ExpandSubFolders;
                    result.right = (int)securityFolder.FolderRight;
                    result.files = securityFolder.FilesOnly;
                    //Report download and upload rights are defined per folder in the security
                    result.reportdownload = securityFolder.AllowReportDownload;
                    result.upload = securityFolder.AllowUpload;
                    //Optional tree view icon defined on the folder (group with the highest weight wins when several define it)
                    if (!string.IsNullOrEmpty(securityFolder.Icon)) result.icon = Parameter.GetFontAwesomeIcon(securityFolder.Icon);
                }
            }
            return result;
        }

        /// <summary>
        /// Fills the sub-folders of a folder applying the user's security rights.
        /// </summary>
        public void FillFolder(SWIFolder folder)
        {
            List<SWIFolder> subFolders = new List<SWIFolder>();
            if (folder.IsPersonal && PersonalFolderRight == PersonalFolderRight.None) return;

            string folderPath = folder.GetFullPath();
            foreach (string subFolder in Directory.GetDirectories(folderPath))
            {
                // _Agents and _Schedules are hidden system folders – never expose them in the browser
                if (folder.IsPersonal && Repository.IsPersonalSystemFolder(Path.GetFileName(subFolder))) continue;
                // The recycle bin is useless when nothing can be deleted nor restored
                if (folder.IsPersonal && PersonalFolderRight == PersonalFolderRight.Execute && Path.GetFileName(subFolder) == Repository.RecycleBinFolderName) continue;

                SWIFolder sub = GetFolder(folder.Combine(subFolder));
                //Add if right on this folder, or a sub folder is defined with this root
                if ((sub.right > 0) || SecurityGroups.Exists(i => i.Folders.Exists(j => FileHelper.ConvertOSFilePath(j.Path).StartsWith(sub.path + (sub.path == Path.DirectorySeparatorChar.ToString() ? "" : Path.DirectorySeparatorChar.ToString())) && j.FolderRight != FolderRight.None)))
                {
                    FillFolder(sub);
                    subFolders.Add(sub);
                }
            }
            folder.folders = subFolders;
        }

        /// <summary>
        /// Adds the folders having rights (recursively) to the result list.
        /// </summary>
        void AddValidFolders(SWIFolder folder, List<SWIFolder> result)
        {
            if (folder.right == 0)
            {
                //Add only folder with rights
                foreach (var childFolder in folder.folders)
                {
                    AddValidFolders(childFolder, result);
                }
            }
            else
            {
                result.Add(folder);
            }
        }

        /// <summary>
        /// Build the current folders of the user (including Personal folders) and execute the Folders Scripts of the user's security groups.
        /// </summary>
        public void SetFolders()
        {
            List<SWIFolder> result = new List<SWIFolder>();
            //Personal
            if (PersonalFolderRight != PersonalFolderRight.None)
            {
                //Ensure the recycle bin folder exists so it is always shown in the tree, even when empty
                Security.Repository.GetRecycleBinFolder(this);
                var personalFolder = GetFolder(SWIFolder.GetPersonalRoot());
                FillFolder(personalFolder);
                result.Add(personalFolder);
            }
            //Report
            var folder = GetFolder(Path.DirectorySeparatorChar.ToString());
            FillFolder(folder);
            if (ShowAllFolders)
            {
                result.Add(folder);
            }
            else
            {
                AddValidFolders(folder, result);
            }

            //Repository folders (Danger Zone): one top-level node per distinct configured folder, outside the Reports tree
            var repoRoots = new List<string>();
            foreach (var group in SecurityGroups)
            {
                foreach (var repoFolder in group.RepositoryFolders)
                {
                    if (repoFolder.FolderRight == RepositoryFolderRight.None) continue;
                    var norm = SecurityRepositoryFolder.Normalize(repoFolder.Path);
                    //Conflict safety net: ignore anything pointing at or inside the Reports tree
                    if (SecurityRepositoryFolder.IsUnderReports(norm)) continue;
                    if (repoRoots.Contains(norm)) continue;
                    repoRoots.Add(norm);

                    var repoNode = GetFolder(SWIFolder.GetRepositoryRoot() + norm);
                    if (repoNode.right > 0 && Directory.Exists(repoNode.GetFullPath()))
                    {
                        FillFolder(repoNode);
                        result.Add(repoNode);
                    }
                }
            }

            //Folders Script
            Folders = result;
            ScriptNumber = 1;
            foreach (var group in SecurityGroups.Where(i => !string.IsNullOrEmpty(i.FoldersScript)).OrderBy(i => i.Name))
            {
                RazorHelper.CompileExecute(group.FoldersScript, this);
                ScriptNumber++;
            }
        }

        /// <summary>
        /// Current folder detail of the user
        /// </summary>
        public SWIFolderDetail FolderDetail = new SWIFolderDetail();

        /// <summary>
        /// Current script execution number when several Folders or Folder Detail scripts are executed.
        /// </summary>
        public int ScriptNumber = 0;

        /// <summary>
        /// List of all SWIFolderDetail of the user. The list is built when the user browse the folders.
        /// </summary>
        public List<SWIFolderDetail> FolderDetails = new List<SWIFolderDetail>();

        /// <summary>
        /// Current reports web menu of the user (used for Folder Detail Scripts)
        /// </summary>
        public SWIWebMenu WebMenu = new SWIWebMenu();

        /// <summary>
        /// Current SecurityUserProfile
        /// </summary>
        public SecurityUserProfile Profile = new SecurityUserProfile();

        /// <summary>
        /// The folder path (SWI format) the user is currently browsing in the web interface.
        /// Set by SWIGetFolderDetail each time the user navigates to a folder.
        /// Empty string means the Reports root; ":" means the Personal root.
        /// </summary>
        public string CurrentFolder = "";

        /// <summary>
        /// User email if set during login process
        /// </summary>
        public string Email;

        /// <summary>
        /// Custom string got in user profile
        /// </summary>
        public string Tag;

        /// <summary>
        /// Custom string got in user profile
        /// </summary>
        public string Tag2;

        /// <summary>
        /// Business context of the user, set by the Security Provider script during the login (e.g. subscriber, tier, quotas) and read by the other scripts (Pre/Post SQL of the data sources, report and tool scripts). Keys are case-insensitive. The values stay on the server: they are not sent to the browser.
        /// </summary>
        public Dictionary<string, string> Properties { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Returns the value of a property set by the Security Provider, or the default value if the property is not defined
        /// </summary>
        public string GetProperty(string name, string defaultValue = "")
        {
            return Properties.TryGetValue(name, out var value) && value != null ? value : defaultValue;
        }

        /// <summary>
        /// Optional limit of the MCP tool calls, set by the Security Provider script: called with the tool name before each tool call of the MCP server, returns null to execute the call or the message sent to the MCP client to refuse it.
        /// </summary>
        public Func<string, string> CheckMcpCall = null;

        /// <summary>
        /// Optional consumption of the MCP server, set by the Security Provider script: called after each tool call executed by the MCP server with the tool name and true if the call has failed.
        /// </summary>
        public Action<string, bool> OnMcpCall = null;

        /// <summary>
        /// Optional limit of the AI chats, set by the Security Provider script: called before each message sent to an AI agent, returns null to send the message or the message displayed to refuse it.
        /// </summary>
        public Func<string> CheckAIChat = null;

        /// <summary>
        /// Optional AI budget, set by the Security Provider script: called before each message sent to an AI agent, returns the cost the user can still spend (in the currency of the costs of the AI provider) or null for no limit. The chat stops when the cost of the exchange reaches it (the last AI call can exceed it) and a message is refused if the AI provider has no cost configured.
        /// </summary>
        public Func<double?> GetAICostLimit = null;

        /// <summary>
        /// Optional consumption of the AI agents, set by the Security Provider script: called after each exchange with an AI agent (chat message or generation of a title) with the usage and its cost (null if the AI provider has no cost configured).
        /// </summary>
        public Action<AIUsage, double?> OnAIUsage = null;

        /// <summary>
        /// Optional display of the cost of an AI exchange, set by the Security Provider script: called with the cost of the exchange (in the currency of the costs of the AI provider) when the web chat shows the usage, returns the text shown instead of the cost (e.g. the amount billed to the user), or null or empty to show no cost.
        /// </summary>
        public Func<double, string> FormatAICost = null;

        /// <summary>
        /// Optional control of the SQL written by the user or by an AI agent, set by the Security Provider script: called with the SQL text and true if it is a complete statement (false for a part of a statement) before a SQL query of an AI tool and for the SQL of a report written below the Scripts level, returns null to accept it or the reason of the refusal (see <see cref="Seal.Helpers.SqlGuard"/>).
        /// </summary>
        public Func<string, bool, string> CheckSql = null;

        /// <summary>
        /// Executes <see cref="CheckSql"/>: null if the SQL is accepted, otherwise the reason of the refusal (an exception of the script refuses the SQL).
        /// </summary>
        public string GetSqlRefusal(string sql, bool isStatement)
        {
            if (CheckSql == null) return null;
            try
            {
                return CheckSql(sql, isStatement);
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("SecurityUser.CheckSql", ex);
                return "the SQL cannot be checked";
            }
        }

        /// <summary>
        /// Executes <see cref="CheckMcpCall"/>: null if the call can be executed, otherwise the refusal message (an exception of the script refuses the call).
        /// </summary>
        public string GetMcpCallRefusal(string toolName)
        {
            if (CheckMcpCall == null) return null;
            try
            {
                return CheckMcpCall(toolName);
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("SecurityUser.CheckMcpCall", ex);
                return "The limits of the user cannot be checked, this call was not executed.";
            }
        }

        /// <summary>
        /// Executes <see cref="CheckAIChat"/>: null if the message can be sent, otherwise the refusal message (an exception of the script refuses the message).
        /// </summary>
        public string GetAIChatRefusal()
        {
            if (CheckAIChat == null) return null;
            try
            {
                return CheckAIChat();
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("SecurityUser.CheckAIChat", ex);
                return "The limits of the user cannot be checked, the message was not sent.";
            }
        }

        /// <summary>
        /// Executes <see cref="GetAICostLimit"/>: the cost the user can still spend or null for no limit (an exception of the script gives 0).
        /// </summary>
        public double? GetAIRemainingCost()
        {
            if (GetAICostLimit == null) return null;
            try
            {
                return GetAICostLimit();
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("SecurityUser.GetAICostLimit", ex);
                return 0;
            }
        }

        /// <summary>
        /// Executes <see cref="OnMcpCall"/> (an exception of the script is logged)
        /// </summary>
        public void NotifyMcpCall(string toolName, bool isError)
        {
            if (OnMcpCall == null) return;
            try
            {
                OnMcpCall(toolName, isError);
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("SecurityUser.OnMcpCall", ex);
            }
        }

        /// <summary>
        /// Executes <see cref="OnAIUsage"/> (an exception of the script is logged)
        /// </summary>
        public void NotifyAIUsage(AIUsage usage, double? cost)
        {
            if (OnAIUsage == null || usage == null) return;
            try
            {
                OnAIUsage(usage, cost);
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("SecurityUser.OnAIUsage", ex);
            }
        }

        /// <summary>
        /// Text of the cost of an AI exchange shown in the web chat: the result of <see cref="FormatAICost"/> if set (an exception of the script shows no cost), otherwise the cost of the AI provider; null if there is no cost to show.
        /// </summary>
        public string GetAICostText(double? cost)
        {
            if (cost == null) return null;
            if (FormatAICost == null) return cost.Value.ToString(cost < 0.1 ? "0.0000" : "0.00", Repository.Instance.CultureInfo);
            try
            {
                var text = FormatAICost(cost.Value);
                return string.IsNullOrEmpty(text) ? null : text;
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("SecurityUser.FormatAICost", ex);
                return null;
            }
        }

        void clearUsageHooks()
        {
            FormatAICost = null;
            CheckMcpCall = null;
            OnMcpCall = null;
            CheckAIChat = null;
            GetAICostLimit = null;
            OnAIUsage = null;
            CheckSql = null;
        }

        /// <summary>
        /// True if the user is authenticated by the server itself from his name: for a scheduled output (see SealSecurity.ProviderForScheduledOutputs), a web schedule, or a request of the MCP server (personal access token or OAuth access token).
        /// There is no password, no HTTP request (Request and WebPrincipal are null) and the script must only load the user from his name (WebUserName). The Two-Factor Authentication is not executed.
        /// </summary>
        public bool ForSchedule = false;

        /// <summary>
        /// True if the user is a guest: set before the Security Provider script for a login without user name if SealSecurity.AllowGuest is true (the script may change it): no personal folder, the profile is neither loaded nor saved (it stays in the session) and the Web Report Server shows a 'Login' button instead of 'Disconnect', without the profile and the schedules.
        /// </summary>
        public bool IsGuest = false;

        /// <summary>
        /// True if the user has logged in to the Web Report Server with the Two-Factor Authentication or with the OpenID Connect single sign-on (see AIServerConfiguration.McpOAuthRequireStrongLogin)
        /// </summary>
        public bool StrongAuthentication = false;

        /// <summary>
        /// Parameters for authentication: User name
        /// </summary>
        public string WebUserName = "";

        /// <summary>
        /// Parameters for authentication: Password
        /// </summary>
        public string WebPassword = "";

        /// <summary>
        /// Change Password: current password typed by the user, to be checked by the Change Password Script when the user has no login in the security file (WebPassword is the new password)
        /// </summary>
        public string WebCurrentPassword = "";

        /// <summary>
        /// Web host name
        /// </summary>
        public string WebHostName = "";

        /// <summary>
        /// Current SessionID
        /// </summary>
        public string SessionID = "";

        /// <summary>
        /// Parameters for authentication: Token
        /// </summary>
        public string Token = null;

        /// <summary>
        /// Parameters for authentication: Security code sent by the user for 2FA
        /// </summary>
        public string WebSecurityCode = "";

        /// <summary>
        /// Parameters for authentication: Security code generated for 2FA
        /// </summary>
        public string SecurityCode = null;

        /// <summary>
        /// Parameters for authentication: Security code message generated for 2FA
        /// </summary>
        public string SecurityCodeMessage = null;

        /// <summary>
        /// Parameters for authentication: Security code generation date for 2FA
        /// </summary>
        public DateTime SecurityCodeGeneration = DateTime.MinValue;

        /// <summary>
        /// Number of tries to check the security code for 2FA
        /// </summary>
        public int SecurityCodeTries = 0;

        /// <summary>
        /// Parameters for authentication: value of the cookie of a trusted browser sent by the browser (see SealSecurity.TwoFATrustDays)
        /// </summary>
        public string TrustedBrowserToken = null;

        /// <summary>
        /// True if the security code of the Two-Factor Authentication was skipped because the browser is trusted (valid cookie of SealSecurity.TwoFATrustDays)
        /// </summary>
        public bool TrustedBrowser = false;

        /// <summary>
        /// Parameters for authentication: The Request done for the login
        /// </summary>
        public HttpRequest Request = null;

        /// <summary>
        /// The current Windows IPrincipal
        /// </summary>
        public IPrincipal WebPrincipal = null;

        /// <summary>
        /// The current Windows Identity
        /// </summary>
        public WindowsIdentity Identity = null;

        /// <summary>
        /// The current UserPrincipal if connected with the AD
        /// </summary>
        public UserPrincipal UserPrincipal = null;

        /// <summary>
        /// True if the user is authenticated and part of a group
        /// </summary>
        public bool IsAuthenticated
        {
            get { return string.IsNullOrEmpty(SecurityCode) && SecurityGroups.Count > 0; }
        }

        /// <summary>
        /// Constructor
        /// </summary>
        public SecurityUser(SealSecurity security)
        {
            Security = security;
        }

        /// <summary>
        /// Load the user profile from its file. Without the right to edit the profile (EditProfile of the default group), the options of the profile
        /// (culture, startup, execution mode, default connections) are those of the group: the values saved before are ignored.
        /// Without the right to choose the connections (EditConnections), the default connections saved before are ignored.
        /// </summary>
        public void LoadProfile()
        {
            if (File.Exists(ProfilePath)) Profile = SecurityUserProfile.LoadFromFile(ProfilePath);
            Profile.Path = ProfilePath;
            if (!EditProfile)
            {
                Profile.Culture = "";
                Profile.OnStartup = StartupOptions.Default;
                Profile.StartUpReport = "";
                Profile.StartupReportName = "";
                Profile.ExecutionMode = ExecutionMode.Default;
            }
            if (!EditConnections) Profile.Connections.Clear();
        }

        /// <summary>
        /// Save the user profile (recent reports, favorites, last folder, AI panel...), also without the right to edit its options
        /// </summary>
        public bool SaveProfile()
        {
            try
            {
                if (!IsGuest) Profile.SaveToFile();
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("SaveProfile", ex);
                return false;
            }

            return true;
        }

        private PersonalFolderRight? _persFolderRight = null;
        /// <summary>
        /// Right for the personal folder (none for a guest: the guests would share the same folder)
        /// </summary>
        public PersonalFolderRight PersonalFolderRight
        {
            get
            {
                if (IsGuest) return PersonalFolderRight.None;
                if (_persFolderRight == null)
                {
                    foreach (var group in SecurityGroups)
                    {
                        if (_persFolderRight == null || _persFolderRight < group.PersFolderRight) _persFolderRight = group.PersFolderRight;
                    }
                    if (_persFolderRight == null) _persFolderRight = PersonalFolderRight.None;
                }
                return _persFolderRight.Value;
            }
        }

        /// <summary>
        /// True if the user can download the report definitions stored in his personal folder.
        /// The most permissive setting among the groups granting a personal folder applies.
        /// </summary>
        public bool PersonalFolderReportDownload
        {
            get { return PersonalFolderRight != PersonalFolderRight.None && SecurityGroups.Any(g => g.PersFolderRight != PersonalFolderRight.None && g.PersonalFolderReportDownload); }
        }

        /// <summary>
        /// True if the user can upload files and reports into his personal folder.
        /// The most permissive setting among the groups granting a personal folder applies.
        /// </summary>
        public bool PersonalFolderUpload
        {
            get { return PersonalFolderRight != PersonalFolderRight.None && SecurityGroups.Any(g => g.PersFolderRight != PersonalFolderRight.None && g.PersonalFolderUpload); }
        }

        /// <summary>
        /// Obsolete, use <see cref="ReportCodeLevel"/>: true if the user has at least the 'Sql' level.
        /// </summary>
        [Obsolete("Use ReportCodeLevel: SqlModel = true is ReportCodeLevel >= Sql")]
        public bool SqlModel
        {
            get { return ReportCodeLevel >= ReportCodeLevel.Sql; }
        }

        /// <summary>
        /// The code the user can write in the reports he saves (Web Report Server, AI Agents) and the raw SQL queries of the AI tools ('Sql' level): the highest level of his groups.
        /// </summary>
        public ReportCodeLevel ReportCodeLevel
        {
            get
            {
                var result = ReportCodeLevel.Metadata;
                foreach (var group in SecurityGroups)
                {
                    if (group.ReportCodeLevel > result) result = group.ReportCodeLevel;
                }
                return result;
            }
        }

        /// <summary>
        /// If true, folders view is shown
        /// </summary>
        public bool ShowFoldersView
        {
            get
            {
                return SecurityGroups.Any(group => group.ShowFoldersView);
            }
        }

        /// <summary>
        /// True if folders with no right are also shown
        /// </summary>
        public bool ShowAllFolders
        {
            get
            {
                return SecurityGroups.Any(group => group.ShowAllFolders);
            }
        }

        /// <summary>
        /// True if user can edit his profile: right of the default group, as checked when the profile is loaded and saved
        /// </summary>
        public bool EditProfile
        {
            get
            {
                return DefaultGroup?.EditProfile ?? false;
            }
        }

        /// <summary>
        /// True if user can choose in his profile the default connections of the data sources: right of the default group, with the right to edit the profile
        /// </summary>
        public bool EditConnections
        {
            get
            {
                return EditProfile && DefaultGroup.EditConnections;
            }
        }

        /// <summary>
        /// True if the web schedules are available for the user: the Seal Report Scheduler is used and the user can be authenticated from his name.
        /// A report can be scheduled with the right 'Edit schedules' (FolderRight.Schedule) or 'Edit' on its folder.
        /// </summary>
        public bool CanUseWebSchedules
        {
            get
            {
                return Security.Repository.UseSealScheduler && !string.IsNullOrEmpty(WebUserName);
            }
        }

        /// <summary>
        /// True if user can see the detail of exceptions (error message and stack trace) in the Web Report Server.
        /// </summary>
        public bool ShowErrorDetail
        {
            get
            {
                return SecurityGroups.Any(group => group.ShowErrorDetail);
            }
        }

        bool _tryAgain = true; //Try again to get rid of Load Assemblies exceptions...
        /// <summary>
        /// Authenticate the user using the current security script
        /// </summary>
        public void Authenticate()
        {
            Error = "";
            Warning = "";
            Properties.Clear();
            clearUsageHooks();
            //Guest by default for a login without user name when the guests are allowed: the script may set it back to false (e.g. Windows authentication)
            IsGuest = Security.AllowGuest && string.IsNullOrEmpty(WebUserName) && !ForSchedule;
            string script = (Security.UseCustomScript && !string.IsNullOrEmpty(Security.Script) ? Security.Script : Security.ProviderScript);
            if (string.IsNullOrEmpty(script)) throw new Exception("No Security Script to execute. Check the rights to access the repository Security.xml file...");
            try
            {
                RazorHelper.CompileExecute(script, this);
            }
            catch (Exception ex)
            {
                if (_tryAgain)
                {
                    ex = null;
                    _tryAgain = false;
                    try
                    {
                        RazorHelper.CompileExecute(script, this);
                    }
                    catch (Exception ex2)
                    {
                        ex = ex2;
                    }
                }

                if (ex != null)
                {
                    SecurityGroups.Clear();
                    Error = ex.Message;
                }
            }

            //Scheduled output: no Two-Factor Authentication and no logged user
            if (ForSchedule) return;

            //Trusted browser: the Two-Factor Authentication was done in the previous days, the password has just been checked
            TrustedBrowser = string.IsNullOrEmpty(Error) && Security.TwoFAActive && !IsGuest && SecurityGroups.Count > 0 && Security.IsTrustedBrowser(TrustedBrowserToken, WebUserName);
            if (TrustedBrowser) StrongAuthentication = true;
            else if (string.IsNullOrEmpty(Error) && Security.TwoFAActive)
            {
                script = Security.TwoFAGenerationScriptEffective;
                try
                {
                    RazorHelper.CompileExecute(script, this);
                }
                catch (Exception ex)
                {
                    SecurityGroups.Clear();
                    Error = ex.Message;
                }
            }

            SealSecurity.AddLoggedUsed(this);
        }

        /// <summary>
        /// Logout the user
        /// </summary>
        public void Logout()
        {
            SecurityGroups.Clear();
            Properties.Clear();
            clearUsageHooks();
            SealSecurity.RemoveLoggedUsed(this);
        }

        /// <summary>
        /// Default group of the user
        /// </summary>
        public SecurityGroup DefaultGroup
        {
            get
            {
                return SecurityGroups.OrderByDescending(i => i.Weight).FirstOrDefault();
            }
        }

        /// <summary>
        /// AI Agent configurations of the web chat assigned to this user via the DefaultGroup AgentGUIDs (enabled agents having the channel Web or Web and MCP).
        /// Returns an empty list if no group is set or no enabled agents are found.
        /// </summary>
        public List<AIAgentConfiguration> AgentConfigurations
        {
            get { return getAgentConfigurations(a => a.IsWebAgent); }
        }

        /// <summary>
        /// AI Agent configurations of the MCP server assigned to this user via the DefaultGroup AgentGUIDs (enabled agents having the channel MCP or Web and MCP).
        /// Returns an empty list if no group is set, if no agent is found or if the MCP server is not enabled.
        /// </summary>
        public List<AIAgentConfiguration> McpAgentConfigurations
        {
            get
            {
                //MCP server disabled, or no MCP access for the default group of the user
                if (!Repository.Instance.AIConfiguration.McpServerEnabled || DefaultGroup?.McpAccess == false) return new List<AIAgentConfiguration>();
                return getAgentConfigurations(a => a.IsMcpAgent);
            }
        }

        List<AIAgentConfiguration> getAgentConfigurations(Func<AIAgentConfiguration, bool> filter)
        {
            var group = DefaultGroup;
            if (group == null) return new List<AIAgentConfiguration>();
            return group.AgentGUIDs
                .Select(guid => Repository.Instance.AIConfiguration.AIAgents.Find(a => a.GUID == guid && filter(a)))
                .Where(a => a != null)
                .ToList();
        }

        /// <summary>
        /// First AI Agent configuration assigned to this user via the DefaultGroup AgentGUIDs.
        /// Returns null if no group is set or no enabled agents are found.
        /// </summary>
        public AIAgentConfiguration AgentConfiguration
        {
            get { return AgentConfigurations.FirstOrDefault(); }
        }

        /// <summary>
        /// Default AI Agent configuration for this user. Resolution order: the last agent the user
        /// selected (<see cref="SecurityUserProfile.LastAgentGUID"/>), then the server's
        /// <see cref="Seal.AI.AIServerConfiguration.DefaultAgentGUID"/>, then the first assigned agent.
        /// Each candidate must still be among the agents assigned to the user.
        /// </summary>
        public AIAgentConfiguration DefaultAgentConfiguration
        {
            get
            {
                var configs = AgentConfigurations;

                var lastGuid = Profile?.LastAgentGUID;
                if (!string.IsNullOrEmpty(lastGuid))
                {
                    var last = configs.FirstOrDefault(a => a.GUID == lastGuid);
                    if (last != null) return last;
                }

                var defaultGuid = Repository.Instance.AIConfiguration.DefaultAgentGUID;
                if (!string.IsNullOrEmpty(defaultGuid))
                {
                    var match = configs.FirstOrDefault(a => a.GUID == defaultGuid);
                    if (match != null) return match;
                }

                return configs.FirstOrDefault();
            }
        }

        /// <summary>
        /// Find a security folder from a given name
        /// </summary>
        public SecurityFolder FindSecurityFolder(string folder)
        {
            if (Security == null) return null;
            return Security.FindSecurityFolder(SecurityGroups, folder);
        }

        /// <summary>
        /// Find a repository security folder from a given repository-relative path (without the Repository prefix)
        /// </summary>
        public SecurityRepositoryFolder FindRepositorySecurityFolder(string finalPath)
        {
            if (Security == null) return null;
            return Security.FindRepositorySecurityFolder(SecurityGroups, finalPath);
        }

        /// <summary>
        /// True if the AI tools can access the given data source for this user.
        /// Data sources are restricted through the DataSourceGUIDs of the user's security groups.
        /// If none of the groups defines a restriction (all lists are empty), all data sources are allowed.
        /// Otherwise the source is allowed when at least one group lists its GUID (additive rights).
        /// </summary>
        public bool CanAccessSource(MetaSource source)
        {
            if (source == null) return false;
            //A Private Data Source must be listed explicitly by a group (an empty list does not grant it)
            if (source.IsPrivate) return SecurityGroups.Exists(g => g.DataSourceGUIDs.Contains(source.GUID));
            //A group with an empty list (or no group at all) grants access to all data sources
            if (SecurityGroups.Count == 0 || SecurityGroups.Exists(g => g.DataSourceGUIDs.Count == 0)) return true;
            return SecurityGroups.Exists(g => g.DataSourceGUIDs.Contains(source.GUID));
        }

        /// <summary>
        /// True if the AI tools can use the given output device for this user.
        /// Output devices are restricted through the OutputDeviceGUIDs of the user's security groups.
        /// If none of the groups defines a restriction (all lists are empty), all output devices are allowed.
        /// Otherwise the device is allowed when at least one group lists its GUID (additive rights).
        /// </summary>
        public bool CanAccessDevice(OutputDevice device)
        {
            if (device == null) return false;
            //A group with an empty list (or no group at all) grants access to all output devices
            if (SecurityGroups.Count == 0 || SecurityGroups.Exists(g => g.OutputDeviceGUIDs.Count == 0)) return true;
            return SecurityGroups.Exists(g => g.OutputDeviceGUIDs.Contains(device.GUID));
        }

        /// <summary>
        /// Add default security groups
        /// </summary>
        public void AddDefaultSecurityGroup()
        {
            if (Security.Groups.Count > 0)
            {
                SecurityGroups.Add(Security.Groups[0]);
            }
            else
            {
                Warning += "No security group defined in the security...\r\n";
            }
        }

        /// <summary>
        /// Add a security group from a given name
        /// </summary>
        public void AddSecurityGroup(string name)
        {
            var newGroup = Security.Groups.FirstOrDefault(i => i.Name == name);
            if (newGroup != null)
            {
                SecurityGroups.Add(newGroup);
            }
            else
            {
                Warning += "Unable to add the security group: " + name + "\r\n";
            }
        }

        /// <summary>
        /// Add security groups from the current Windows group of the logged user
        /// </summary>
        public void AddWindowsGroupToSecurityGroup(bool skipDomainName, string ADcontextType)
        {
            if (_windowsGroups == null)
            {
                _windowsGroups = !string.IsNullOrEmpty(ADcontextType) ? GetWindowsGroupsUsingAD(ADcontextType) : GetWindowsGroupsUsingWindowsIdentity();
            }

            List<string> groups = new List<string>();
            foreach (var group in _windowsGroups) groups.Add(skipDomainName && group.Contains("\\") ? Path.GetFileName(group.ToLower()) : group.ToLower());

            SecurityGroups.AddRange(Security.Groups.Where(i => groups.Contains(i.Name.ToLower())));

            if (SecurityGroups.Count == 0 && _windowsGroups.Count > 0)
            {
                Warning += "Create a security group having one of the following names:\r\n";
                foreach (var group in _windowsGroups)
                {
                    Warning += group + "\r\n";
                }
            }
        }

        List<string> _windowsGroups = null;
        bool _tryAgainWindowsIdentity = true; //Try again to get rid of Load Assemblies exceptions...
        List<string> GetWindowsGroupsUsingWindowsIdentity()
        {
            var result = new List<string>();
            try
            {
                var identity = Identity;
                if (WebPrincipal != null) identity = WebPrincipal.Identity as WindowsIdentity;
                if (identity != null)
                {
                    foreach (IdentityReference group in identity.Groups)
                    {
                        result.Add(group.Translate(typeof(NTAccount)).ToString());
                    }
                }
            }
            catch (Exception ex)
            {
                if (_tryAgainWindowsIdentity)
                {
                    _tryAgainWindowsIdentity = false;
                    result = GetWindowsGroupsUsingWindowsIdentity();
                }
                else
                {
                    Warning += "Error getting groups using WindowsIdentity, try with the AD option...\r\n" + ex.Message + "\r\n";
                }
            }
            return result;
        }

        bool _tryAgainAD = true; //Try again to get rid of Load Assemblies exceptions...
        List<string> GetWindowsGroupsUsingAD(string contextType)
        {
            var result = new List<string>();
            try
            {
                // set up domain context
                UserPrincipal = null;
                PrincipalContext context = new PrincipalContext((ContextType)Enum.Parse(typeof(ContextType), contextType));
                string name = WebUserName;
                if (WebPrincipal != null) name = WebPrincipal.Identity.Name;
                if (Identity != null) name = Identity.Name;

                var user = new UserPrincipal(context);
                user.SamAccountName = name;
                var searcher = new PrincipalSearcher(user);
                user = searcher.FindOne() as UserPrincipal;
                if (user == null) user = UserPrincipal.FindByIdentity(context, name);

                if (user != null)
                {
                    UserPrincipal = user;
                    var groups = user.GetAuthorizationGroups();
                    // enumerate over them
                    foreach (Principal p in groups)
                    {
                        result.Add(p.Name);
                    }
                }
                else throw new Exception("Unable to find user:" + name);
            }
            catch (Exception ex)
            {
                if (_tryAgainAD)
                {
                    _tryAgainAD = false;
                    result = GetWindowsGroupsUsingAD(contextType);
                }
                else
                {
                    Warning += "Error getting groups using AD...\r\n" + ex.Message + "\r\n";
                }
            }
            return result;
        }

        /// <summary>
        /// Authenticate a login with a password and set his groups.
        /// For a user authenticated by the server itself from his name (<see cref="ForSchedule"/>: scheduled output, MCP access token), the password is not checked.
        /// </summary>
        public bool LoginAuthentication(string id, string password)
        {
            if (!string.IsNullOrEmpty(id))
            {
                var login = Security.Logins.FirstOrDefault(i => i.Id.ToLower() == id.ToLower());
                if (login != null)
                {
                    if (ForSchedule || login.CheckPassword(password))
                    {
                        //Add the groups defined for the login
                        foreach (var groupId in login.GroupIds)
                        {
                            var newGroup = Security.Groups.FirstOrDefault(i => i.GUID == groupId);
                            if (newGroup != null)
                            {
                                SecurityGroups.Add(newGroup);
                            }
                        }
                        Login = login;
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Summary of the authentication
        /// </summary>
        public string AuthenticationSummary
        {
            get
            {
                string message = IsAuthenticated ? "SUCCESS: User is authenticated\r\n" : "ERROR: Authentication failed\r\n";
                if (!string.IsNullOrEmpty(WebUserName)) message += string.Format("User login name: {0}\r\n", WebUserName);
                if (!string.IsNullOrEmpty(Name)) message += string.Format("User display name: {0}\r\n", Name);
                if (!string.IsNullOrEmpty(SecurityCode)) message += string.Format("Security code generated: {0}\r\n", SecurityCode);
                if (!string.IsNullOrEmpty(WebSecurityCode)) message += string.Format("Security code: {0}\r\n", WebSecurityCode);
                if (SecurityCodeTries != 0) message += string.Format("Security code tries: {0}\r\n", SecurityCodeTries);
                if (TrustedBrowser) message += "Security code skipped: trusted browser\r\n";
                foreach (var group in SecurityGroups)
                {
                    message += string.Format("Security group: {0}\r\n", group.Name);
                }
                if (!string.IsNullOrEmpty(Error)) message += "\r\nError:\r\n" + Error;
                if (!string.IsNullOrEmpty(Warning)) message += "\r\nWarning:\r\n" + Warning;

                return message;
            }
        }

        /// <summary>
        /// List of security group names in a string
        /// </summary>
        public string SecurityGroupsDisplay
        {
            get
            {
                string result = "";
                foreach (var group in SecurityGroups)
                {
                    if (!string.IsNullOrEmpty(result)) result += ";";
                    result += group.Name;
                }
                return result;
            }
        }

        /// <summary>
        /// Returns true if the user belongs to a group given by a name
        /// </summary>
        public bool BelongsToGroup(string groupName)
        {
            return SecurityGroups.Exists(i => i.Name == groupName);
        }

        /// <summary>
        /// Returns the personal folder name
        /// </summary>
        public string GetPersonalFolderName()
        {
            var result = Name;
            if (!string.IsNullOrEmpty(PersonalFolderName)) result = PersonalFolderName;
            else if (!string.IsNullOrEmpty(WebUserName)) result = WebUserName;
            if (string.IsNullOrEmpty(result)) result = "";
            return result;
        }

        private string _profilePath;
        /// <summary>
        /// Profile file path
        /// </summary>
        public string ProfilePath
        {
            get
            {
                if (string.IsNullOrEmpty(_profilePath))
                {
                    _profilePath = Path.Combine(Security.Repository.GetPersonalFolder(this), "_Profile.xml");
                }
                return _profilePath;
            }
        }
        /// <summary>
        /// Profile directory
        /// </summary>
        public string ProfileDirectory
        {
            get
            {
                return Path.GetDirectoryName(ProfilePath);
            }
        }

        /// <summary>
        /// True if the user can execute a report reached from a navigation link (sub-report or report execution):
        /// a sub-report of the 'SubReports' folder (see <see cref="SealSecurity.CanExecuteSubReport"/>), a report of a report folder having a right, or a report of the personal folder of the user.
        /// Any other location is refused.
        /// </summary>
        public bool CanExecuteNavigationReport(string filePath)
        {
            //Only a report file can be executed
            if (string.IsNullOrEmpty(filePath) || !FileHelper.IsReportFile(filePath)) return false;
            var repo = Security.Repository;
            var sep = Path.DirectorySeparatorChar;
            var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
            //Returns the path of dir relative to the folder (single separator for the folder itself), null if dir is not in the folder
            Func<string, string> relativePath = (folder) =>
            {
                folder = Path.GetFullPath(folder).TrimEnd(sep);
                if (dir.Equals(folder, StringComparison.OrdinalIgnoreCase)) return sep.ToString();
                if (dir.StartsWith(folder + sep, StringComparison.OrdinalIgnoreCase)) return dir.Substring(folder.Length);
                return null;
            };

            var path = relativePath(repo.SubReportsFolder);
            if (path != null) return Security.CanExecuteSubReport(SecurityGroups, path);
            path = relativePath(repo.ReportsFolder);
            if (path != null) return GetFolder(path).right > 0;
            if (PersonalFolderRight != PersonalFolderRight.None && relativePath(repo.GetPersonalFolder(this)) != null) return true;
            return false;
        }

        /// <summary>
        /// Returns true when the given physical directory is accessible to this user
        /// with at least <paramref name="minRight"/>.
        /// Mirrors SWIMoveFile: resolves physDir to a SWIFolder path, looks it up in
        /// AllFolders, then applies the same right checks (right==0 → no access;
        /// otherwise the folder right must be at least minRight, e.g. FolderRight.Edit for write operations).
        /// </summary>
        public bool HasFolderRight(string physDir, int minRight)
        {
            var folder = findPhysicalFolder(physDir);
            if (folder == null || folder.right == 0) return false;
            //Rights are ordered: Execute < ExecuteReportOuput < Schedule < Edit
            return folder.right >= minRight;
        }

        /// <summary>
        /// Returns true if the user can read the definition (XML) of the reports of the physical directory: right to edit the reports or to download them.
        /// </summary>
        public bool CanReadReportDefinition(string physDir)
        {
            var folder = findPhysicalFolder(physDir);
            return folder != null && (folder.right >= (int)FolderRight.Edit || (folder.right > 0 && folder.reportdownload));
        }

        /// <summary>
        /// Folder of the user for a physical directory, null if the directory is not one of his folders
        /// </summary>
        SWIFolder findPhysicalFolder(string physDir)
        {
            var repo = Repository.Instance;
            string swiPath;
            if (isInFolder(physDir, repo.ReportsFolder))
            {
                swiPath = string.Equals(physDir, repo.ReportsFolder, StringComparison.OrdinalIgnoreCase)
                    ? Path.DirectorySeparatorChar.ToString()
                    : physDir.Substring(repo.ReportsFolder.Length);
            }
            else if (isInFolder(physDir, repo.PersonalFolder))
            {
                if (PersonalFolderRight == PersonalFolderRight.None) return null;
                var pud = repo.GetPersonalFolder(this);
                if (!isInFolder(physDir, pud)) return null;
                swiPath = string.Equals(physDir, pud, StringComparison.OrdinalIgnoreCase)
                    ? SWIFolder.GetPersonalRoot()
                    : SWIFolder.GetPersonalRoot() + physDir.Substring(pud.Length);
            }
            else if (isInFolder(physDir, repo.RepositoryPath))
            {
                //Repository folder (Danger Zone) - rooted at the repository, outside the Reports/Personal trees
                swiPath = string.Equals(physDir, repo.RepositoryPath, StringComparison.OrdinalIgnoreCase)
                    ? SWIFolder.GetRepositoryRoot()
                    : SWIFolder.GetRepositoryRoot() + physDir.Substring(repo.RepositoryPath.Length);
            }
            else return null; // unknown root – deny

            return AllFolders.FirstOrDefault(f => f.path == swiPath);
        }

    }
}


