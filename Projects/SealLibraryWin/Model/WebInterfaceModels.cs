//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System.Collections.Generic;
using System.IO;
using System.Linq;

//The members of the Seal Web Interface classes are not documented yet
#pragma warning disable CS1591

namespace Seal.Model
{
    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIUserProfile
    {
        public string name;
        public string group;
        public string culture;
        public string language;
        public string folder;
        public bool showfolders;
        public bool editprofile;
        public bool editconnections;
        public bool changepassword;
        public bool showresetpassword;
        public string usertag;
        public StartupOptions onstartup;
        public string startupreport;
        public string startupreportname;
        public string report;
        public string reportname;
        public ExecutionMode executionmode;
        public ExecutionMode groupexecutionmode;
        public List<SWIMetaSource> sources;
        public string sessionId;
        public bool hasagent;
        public bool aipanelopen;
        public int aipanelwidth;
        public bool hasmcp;
        public bool webschedules;
        public List<SWIAccountLink> accountlinks;
        public bool guest;
    }

    /// <summary>
    /// Class used for the Seal Web Interface: account link of the profile (see SealSecurity.AccountLinks), opened through Home/AccountLink
    /// </summary>
    public class SWIAccountLink
    {
        public int index;
        public string label;
    }

    /// <summary>
    /// Class used for the Seal Web Interface: web schedule of a user (see SealSchedule.IsWebSchedule)
    /// </summary>
    public class SWIWebSchedule
    {
        public string guid;
        public string name;
        public bool enabled;
        public string path;
        public string reportname;
        //Output
        public string deviceguid;
        public string devicename;
        public string devicetype;
        public ReportFormat format;
        public string formatname;
        public string folder;
        public string file;
        public string to;
        public string cc;
        public string bcc;
        public string subject;
        public string body;
        public bool html;
        public bool zip;
        public string zippassword;
        public bool haszippassword;
        public bool removezippassword;
        public bool cancel;
        //Schedule
        public TriggerType type;
        public string start;
        public string end;
        public int interval;
        public int[] weekdays;
        public int[] months;
        public int[] days;
        public int repeatinterval;
        public int repeatduration;
        //Restrictions: text of the values (empty if the default values of the report are used)
        public string restrictions;
        public bool hasrestrictions;
        //Information
        public string recurrence;
        public string nextexecution;
        public string lastexecution;
        public string lasterror;
        //Duration of the last execution, e.g. '1 min 05 s'
        public string lastduration;
        //Status: disabled, never, error or ok
        public string status;
        //True if the executions of the report can be displayed (audit enabled)
        public bool hasexecutions;
        //Schedule defined in the report file (ReportSchedule) instead of a web schedule: only its name, state and recurrence are edited
        public bool isreport;
        //Schedule for the tasks of the report (no output), name of the output otherwise
        public bool istasks;
        public string outputname;
        //Name of the schedule of the sequencer report triggering the schedule (its own recurrence is not used)
        public string sequencer;
    }

    /// <summary>
    /// Class used for the Seal Web Interface: output device available for a web schedule
    /// </summary>
    public class SWIWebScheduleDevice
    {
        public string guid;
        public string name;
        public string type;
        public List<string> directories = new List<string>();
        /// <summary>True if the device sends no ZIP file (option 'Compress the result' hidden)</summary>
        public bool nozip;
    }

    /// <summary>
    /// Class used for the Seal Web Interface: web schedule to edit with the choices available
    /// </summary>
    public class SWIWebScheduleEdit
    {
        public SWIWebSchedule schedule;
        public List<SWIWebScheduleDevice> devices = new List<SWIWebScheduleDevice>();
        public List<SWIItem> folders = new List<SWIItem>();
        public List<SWIItem> formats = new List<SWIItem>();
        public List<SWIItem> weekdays = new List<SWIItem>();
        public List<SWIItem> months = new List<SWIItem>();
    }


    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIFolder
    {
        private static string PersonalPrefix = ":";
        private static string RepositoryPrefix = "~";

        /// <summary>
        /// Relative folder path including name
        /// </summary>
        public string path;

        /// <summary>
        /// Folder name
        /// </summary>
        public string name;

        /// <summary>
        /// Full folder path including name
        /// </summary>
        public string fullname;

        /// <summary>
        /// Right applied on the folder files/reports:
        /// 0: No right
        /// 1: Execute reports / View files
        /// 2: Execute reports and outputs / View files
        /// 3: Edit schedules / View files
        /// 4: Edit reports / Manage files
        /// </summary>
        public int right = 0;

        /// <summary>
        /// True if Sql Model and Sql can be edited
        /// </summary>
        public bool sql = false;

        /// <summary>
        /// If true, the folder is expanded after the login
        /// </summary>
        public bool expand = true;

        /// <summary>
        /// If true, only files can be displayed in this folder
        /// </summary>
        public bool files = false;

        /// <summary>
        /// If true, the report definitions (.srex) of this folder can be downloaded. Files are always downloadable.
        /// </summary>
        public bool reportdownload = false;

        /// <summary>
        /// If true, files and reports can be uploaded into this folder.
        /// </summary>
        public bool upload = false;

        /// <summary>
        /// Optional Font Awesome icon class for the folder node in the tree view. If empty, the default icon for the folder type is used.
        /// </summary>
        public string icon = null;

        /// <summary>
        /// Sub-folders management:
        /// 0 do not manage sub-folders
        /// 1 manage sub-folders only as they are defined by the security (no rename or delete allowed)
        /// 2 manage all: create, delete and rename sub-folders
        /// </summary>
        public int manage = 0;

        /// <summary>
        /// Optional type hint for the UI tree (e.g. "bin" for the recycle bin folder)
        /// </summary>
        public string type = "default";

        /// <summary>
        /// List of folder children.
        /// </summary>
        public List<SWIFolder> folders = new List<SWIFolder>();

        public void SetManageFlag(bool useSubFolders, bool manageFolder, bool isDefined)
        {
            if (!useSubFolders) manage = 0;
            //the folder is defined in the security = no rename or delete
            else manage = !manageFolder ? 0 : (isDefined ? 1 : 2);
        }

        public bool IsPersonal
        {
            get { return path.StartsWith(PersonalPrefix); }
        }

        /// <summary>
        /// True if the folder is published from a Repository Folder (rooted at the repository, outside the Reports tree).
        /// </summary>
        public bool IsRepository
        {
            get { return path.StartsWith(RepositoryPrefix); }
        }

        public string FinalPath
        {
            get { return (path.StartsWith(PersonalPrefix) || path.StartsWith(RepositoryPrefix)) ? path.Substring(1) : path; }
        }

        //Helpers
        public static string GetPersonalRoot()
        {
            return PersonalPrefix;
        }

        public static string GetRepositoryRoot()
        {
            return RepositoryPrefix;
        }

        /// <summary>
        /// True if the relative path (separators of the OS) is canonical: no '.' or '..' segment, no empty segment inside the path,
        /// no segment ending with a dot or a space, no ':' after the prefix, and a separator before the first folder name (':\folder', never ':folder').
        /// The security folders are compared with the path as written: '/./System' or '//System' reached the folder System with the rights of the root folder.
        /// </summary>
        public static bool IsCanonicalPath(string path)
        {
            if (path == null) return false;
            var finalPath = (path.StartsWith(PersonalPrefix) || path.StartsWith(RepositoryPrefix)) ? path.Substring(1) : path;
            //':2' would be read as the folder 'eric2' for the user 'eric'
            if (finalPath != "" && finalPath[0] != Path.DirectorySeparatorChar) return false;
            var segments = finalPath.Split(Path.DirectorySeparatorChar);
            for (int i = 0; i < segments.Length; i++)
            {
                var segment = segments[i];
                if (segment == "")
                {
                    //Leading or trailing separator only
                    if (i == 0 || i == segments.Length - 1) continue;
                    return false;
                }
                //Windows ignores the trailing dots and spaces of a name ('System.' is 'System')
                if (segment == "." || segment == ".." || segment.EndsWith(".") || segment.EndsWith(" ") || segment.IndexOfAny(new[] { ':', '/', '\\' }) >= 0) return false;
            }
            return true;
        }

        public static string GetParentPath(string path)
        {
            string result;
            if (path.StartsWith(PersonalPrefix))
            {

                result = path.Length > 1 ? PersonalPrefix + Path.GetDirectoryName(path.Substring(1)) : PersonalPrefix;
                if (result == PersonalPrefix + Path.DirectorySeparatorChar.ToString()) result = PersonalPrefix;
            }
            else
            {
                result = Path.GetDirectoryName(path);
            }
            return result;
        }

        public string Combine(string newName)
        {
            return path + (path.EndsWith(Path.DirectorySeparatorChar.ToString()) ? "" : Path.DirectorySeparatorChar.ToString()) + System.IO.Path.GetFileName(newName);
        }

        //Physical path
        private string _fullPath;
        public void SetFullPath(string fullPath)
        {
            _fullPath = fullPath;
        }
        public string GetFullPath()
        {
            return _fullPath;
        }
    }


    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIFile
    {
        /// <summary>
        /// File path
        /// </summary>
        public string path;

        /// <summary>
        /// File name
        /// </summary>
        public string name;

        /// <summary>
        /// Last modification
        /// </summary>
        public string last;

        /// <summary>
        /// True if the file is a report
        /// </summary>
        public bool isreport;

        /// <summary>
        /// True if the report is a favorite
        /// </summary>
        public bool isfavorite;

        /// <summary>
        /// True if the report definition can be downloaded: the folder allows it and, for a shortcut, the target folder allows it too
        /// </summary>
        public bool reportdownload;

        /// <summary>
        /// True if the file is a shortcut (.srln) referencing a target report or file
        /// </summary>
        public bool isshortcut;

        /// <summary>
        /// For a shortcut, the repository relative path of the resolved target (null otherwise)
        /// </summary>
        public string targetpath;

        /// <summary>
        /// For a shortcut, true if the target report or file cannot be resolved (broken link)
        /// </summary>
        public bool broken;

        /// <summary>
        /// True if the report is a Task (a job): only its Tasks are executed, no result view is rendered
        /// </summary>
        public bool istask;

        /// <summary>
        /// True if the report defines at least one schedule
        /// </summary>
        public bool isscheduled;

        /// <summary>
        /// True if the schedules button is shown: the user can create a web schedule for the report, or edit the schedules defined in the report
        /// </summary>
        public bool showschedules;

        /// <summary>
        /// True if the button 'Views and outputs' is shown: the report has another view or an output the user can execute
        /// </summary>
        public bool showoutputs;

        /// <summary>
        /// Right applied on the file/report:
        /// 0: No right
        /// 1: Execute reports / View files
        /// 2: Execute reports and outputs / View files
        /// 3: Edit schedules / View files
        /// 4: Edit reports / Manage files
        /// </summary>
        public int right;
    }

    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIFolderDetail
    {
        public SWIFolder folder = null;
        public List<SWIFile> files = new List<SWIFile>();
    }

    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIView
    {
        public string guid;
        public string name;
        public string displayname;
    }

    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIOutput
    {
        public string guid;
        public string name;
        public string displayname;
    }

    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIReportDetail
    {
        public List<SWIView> views = new List<SWIView>();
        public List<SWIOutput> outputs = new List<SWIOutput>();
        public bool canschedule;
        /// <summary>
        /// Label of the link creating a web schedule, set by the Schedule Check Script (moment New), the default label if empty
        /// </summary>
        public string schedulelabel;
        public List<SWIWebSchedule> webschedules = new List<SWIWebSchedule>();
        /// <summary>
        /// Schedules defined in the report file, for a user having the right Edit on the report (Seal Report Scheduler only)
        /// </summary>
        public List<SWIWebSchedule> reportschedules = new List<SWIWebSchedule>();
    }

    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIItem
    {
        public string id;
        public string val;
    }

    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIWebMenu
    {
        public List<SWIMenuItem> recentreports = new List<SWIMenuItem>();
        public List<SWIMenuItem> reports = new List<SWIMenuItem>();
        public List<SWIMenuItem> favorites = new List<SWIMenuItem>();
    }

    /// <summary>
    /// Class used for the Seal Web Interface: Communication from the Browser to the Web Report Server
    /// </summary>
    public class SWIMenuItem
    {
        public string path;
        public string viewGUID;
        public string outputGUID;
        public string name;
        public string classes = "";
        public List<SWIMenuItem> items = new List<SWIMenuItem>();
    }

    public class SWIConnection
    {
        public string GUID;
        public string name;
    }

    public class SWIMetaSource
    {
        public string GUID;
        public string name;
        public string connectionGUID;
        public List<SWIConnection> connections = new List<SWIConnection>();
    }

    // ---------------------------------------------------------------
    // Agent chat session serialisation (files)
    // ---------------------------------------------------------------

    /// <summary>
    /// Name of the hidden personal sub-folder used to store agent chat sessions.
    /// The leading underscore signals to the web server that it must not appear
    /// in the folder browser.
    /// </summary>
    public static class AgentFolders
    {
        public const string FolderName  = "_Agents";
        public const string Recents     = "Recents";
        public const string Favorites   = "Favorites";
        public const string FileExt     = ".json";
    }

    /// <summary>
    /// A single tool call stored alongside an AssistantChatMessage that requested tool invocations.
    /// </summary>
    public class ChatSessionToolCall
    {
        /// <summary>Provider-issued call identifier.</summary>
        public string Id          { get; set; }
        /// <summary>Name of the function/tool to invoke.</summary>
        public string FunctionName { get; set; }
        /// <summary>JSON string containing the arguments supplied by the AI.</summary>
        public string Arguments   { get; set; }
    }

    /// <summary>
    /// One message in a persisted chat session.
    /// </summary>
    public class ChatSessionMessage
    {
        /// <summary>Type discriminator: SystemChatMessage | UserChatMessage | AssistantChatMessage | ToolChatMessage</summary>
        public string Type    { get; set; }
        /// <summary>Plain-text content of the message.</summary>
        public string Content { get; set; }
        /// <summary>Tool call id – only set for ToolChatMessage entries.</summary>
        public string ToolCallId { get; set; }
        /// <summary>
        /// Tool calls requested by the agent.
        /// Only non-null for AssistantChatMessage entries where the AI invoked one or more tools.
        /// </summary>
        public List<ChatSessionToolCall> ToolCalls { get; set; }
    }

    /// <summary>
    /// Root object for a chat-session file.
    /// </summary>
    public class ChatSessionFile
    {
        /// <summary>Key/value metadata: Type, Name, Description, Instance, …</summary>
        public List<StringPair> Infos    { get; set; } = new List<StringPair>();
        /// <summary>Full conversation history, system prompt included.</summary>
        public List<ChatSessionMessage> Messages { get; set; } = new List<ChatSessionMessage>();

        // Convenience accessors
        public string GetInfo(string key) =>
            Infos?.FirstOrDefault(i => i.Key == key)?.Value;

        public void SetInfo(string key, string value)
        {
            var existing = Infos.FirstOrDefault(i => i.Key == key);
            if (existing != null) existing.Value = value;
            else Infos.Add(new StringPair { Key = key, Value = value });
        }
    }

    /// <summary>
    /// Summary of a single chat-session file returned by SAIGetAgentChats.
    /// </summary>
    public class ChatSessionInfo
    {
        public string Name        { get; set; }
        public string Type        { get; set; }
        public string Description { get; set; }
        public string Instance    { get; set; }
        public string FileName    { get; set; }
        public bool   IsFavorite  { get; set; }
        public string LastModified { get; set; }
    }
}