//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.ComponentModel;
using Seal.AI;
using Seal.Helpers;

#if WINDOWS
using DynamicTypeDescriptor;
using Seal.Forms;
using System.Drawing.Design;
#endif

namespace Seal.Model
{
    /// <summary>
    /// A SecurityGroup defines all the security applied to a user belonging to the group
    /// </summary>
    public class SecurityGroup : RootEditor
    {
#if WINDOWS
        #region Editor
        protected override void UpdateEditorAttributes()
        {
            if (_dctd != null)
            {
                //Disable all properties
                foreach (var property in Properties) property.SetIsBrowsable(false);
                //Then enable
                GetProperty("Name").SetIsBrowsable(true);
                GetProperty("Folders").SetIsBrowsable(true);
                GetProperty("RepositoryFolders").SetIsBrowsable(true);
                GetProperty("SubReportFolders").SetIsBrowsable(true);
                GetProperty("FoldersScript").SetIsBrowsable(true);
                GetProperty("FolderDetailScript").SetIsBrowsable(true);
                GetProperty("MenuScript").SetIsBrowsable(true);

                GetProperty("ReportCodeLevel").SetIsBrowsable(true);
                GetProperty("DataSourceGUIDs").SetIsBrowsable(true);
                GetProperty("OutputDeviceGUIDs").SetIsBrowsable(true);

                GetProperty("OnStartup").SetIsBrowsable(true);
                GetProperty("StartupReport").SetIsBrowsable(true);
                GetProperty("StartupReportName").SetIsBrowsable(true);
                GetProperty("ExecutionMode").SetIsBrowsable(true);
                GetProperty("Weight").SetIsBrowsable(true);
                GetProperty("ShowErrorDetail").SetIsBrowsable(true);
                GetProperty("EditProfile").SetIsBrowsable(true);
                GetProperty("EditConnections").SetIsBrowsable(true);
                GetProperty("AgentGUIDs").SetIsBrowsable(true);
                GetProperty("McpAccess").SetIsBrowsable(true);
                GetProperty("Culture").SetIsBrowsable(true);
                GetProperty("LogoName").SetIsBrowsable(true);
                GetProperty("PersFolderRight").SetIsBrowsable(true);
                GetProperty("PersonalFolderReportDownload").SetIsBrowsable(true);
                GetProperty("PersonalFolderUpload").SetIsBrowsable(true);
                GetProperty("ShowFoldersView").SetIsBrowsable(true);
                GetProperty("ShowAllFolders").SetIsBrowsable(true);

                TypeDescriptor.Refresh(this);
            }
        }
        #endregion

#endif

        /// <summary>
        /// The unique identifier
        /// </summary>
        public string GUID {get; set; }


        string _name = "Group";
        /// <summary>
        /// The security group name
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("\t\t\t\tName"), Description("The security group name."), Id(1, 1)]
#endif
        public string Name
        {
            get { return _name; }
            set { _name = value; }
        }

        /// <summary>
        /// The report folder configurations for this group used for Web Publication of reports (relative to the repository 'Reports' folder). By default, report folders have no right.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("\t\t\tReport folders"), Description("The report folder configurations for this group used for Web Publication of reports (relative to the repository 'Reports' folder). By default, report folders have no right."), Id(2, 1)]
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
#endif
        public List<SecurityFolder> Folders { get; set; } = new List<SecurityFolder>();
        /// <summary>
        /// Serialize Folders only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeFolders() { return Folders.Count > 0; }

        /// <summary>
        /// The sub-report folder configurations for this group (relative to the repository 'SubReports' folder). A sub-report folder is protected once a group declares it: only the users of a group having the right Execute on it can then execute its sub-reports. By default, the sub-reports can be executed by all the users from the navigation links of their reports.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("\t\t\tSub-report folders"), Description("The sub-report folder configurations for this group (relative to the repository 'SubReports' folder). A sub-report folder is protected once a group declares it: only the users of a group having the right Execute on it can then execute its sub-reports. By default, the sub-reports can be executed by all the users from the navigation links of their reports."), Id(3, 1)]
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
#endif
        public List<SecuritySubReportFolder> SubReportFolders { get; set; } = new List<SecuritySubReportFolder>();
        /// <summary>
        /// Serialize SubReportFolders only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSubReportFolders() { return SubReportFolders.Count > 0; }

        /// <summary>
        /// DANGER ZONE: The repository folder configurations for this group. Unlike Report Folders, these can publish ANY folder located under the
        /// repository root (Views, Sources, Settings, Security...), outside the 'Reports' tree. By default, repository folders have no right.
        /// </summary>
#if WINDOWS
        [Category("Danger Zone"), DisplayName("Repository folders"), Description("⚠ DANGER ZONE: The repository folders published for this group. Unlike Report folders, these can publish ANY folder located under the repository root (Views, Sources, Settings, Security...), outside the 'Reports' tree. Exposing such folders - especially with Upload enabled - can leak sensitive data or allow remote code execution (uploaded server-executed templates). A folder pointing at or inside the 'Reports' tree is forbidden here and ignored at runtime; use 'Report folders' for that. By default, repository folders have no right."), Id(1, 9)]
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
#endif
        public List<SecurityRepositoryFolder> RepositoryFolders { get; set; } = new List<SecurityRepositoryFolder>();
        /// <summary>
        /// Serialize RepositoryFolders only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeRepositoryFolders() { return RepositoryFolders.Count > 0; }

        /// <summary>
        /// Define the right of the dedicated personal folder for each user of the group
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("\t\t\tPersonal folder"), Description("Define the right of the dedicated personal folder for each user of the group."), Id(4, 1)]
        [TypeConverter(typeof(NamedEnumConverter))]
        [DefaultValue(PersonalFolderRight.None)]
#endif
        public PersonalFolderRight PersFolderRight { get; set; } = PersonalFolderRight.None;

        /// <summary>
        /// If true, the user can download the report definition (the .srex file) of the reports stored in his personal folder. Since the Web Report Server has no report editor, this download is the only way to extract a report definition; disable it to keep definitions on the server.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("\t\t\tPersonal folder report definition download"), Description("If true, the user can download the report definition (the .srex file) of the reports stored in his personal folder. Since the Web Report Server has no report editor, this download is the only way to extract a report definition; keep it disabled to keep definitions on the server."), Id(5, 1)]
        [DefaultValue(false)]
#endif
        public bool PersonalFolderReportDownload { get; set; } = false;
        /// <summary>
        /// Serialize PersonalFolderReportDownload only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializePersonalFolderReportDownload() { return PersonalFolderReportDownload; }

        /// <summary>
        /// If true, the user can upload files and reports into his personal folder. DANGER ZONE: an uploaded report may contain tasks that execute code on the server.
        /// </summary>
#if WINDOWS
        [Category("Danger Zone"), DisplayName("\tPersonal folder upload"), Description("If true, the user can upload files and reports into his personal folder.\r\n⚠ DANGER ZONE: an uploaded report may contain tasks that execute code on the server. Only allow upload for groups you fully trust."), Id(2, 9)]
        [DefaultValue(false)]
#endif
        public bool PersonalFolderUpload { get; set; } = false;
        /// <summary>
        /// Serialize PersonalFolderUpload only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializePersonalFolderUpload() { return PersonalFolderUpload; }

        /// <summary>
        /// If true, the folders view of the reports is shown
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("\t\t\tShow folder navigation"), Description("If true, the folder navigation of the reports is shown."), Id(5, 1)]
        [DefaultValue(true)]
#endif
        public bool ShowFoldersView { get; set; } = true;

        /// <summary>
        /// If true, parent folder with no rights are also shown in the tree view
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("\t\t\tShow empty parent folders"), Description("If true, parent folders the user has no rights on are still shown in the navigation as empty pass-through nodes."), Id(6, 1)]
        [DefaultValue(false)]
#endif
        public bool ShowAllFolders { get; set; } = false;

        /// <summary>
        /// Optional script executed to define/modify the folders published in the Web Report Server. If the user belongs to several groups, scripts are executed sequentially sorted by group name.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("\tFolders script"), Description("Optional script executed to define/modify the folders published in the Web Report Server. If the user belongs to several groups, scripts are executed sequentially sorted by group name."), Id(10, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string FoldersScript { get; set; }

        /// <summary>
        /// Optional script executed to define/modify the reports published in the Web Report Server for a given folder. If the user belongs to several groups, scripts are executed sequentially sorted by group name.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("Folder detail script"), Description("Optional script executed to define/modify the reports published in the Web Report Server for a given folder. If the user belongs to several groups, scripts are executed sequentially sorted by group name."), Id(11, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string FolderDetailScript { get; set; }

        /// <summary>
        /// Optional script executed to define/modify the reports menu of the Web Report Server. If the user belongs to several groups, scripts are executed sequentially sorted by group name.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("Menu script"), Description("Optional script executed to define/modify the reports menu of the Web Report Server. If the user belongs to several groups, scripts are executed sequentially sorted by group name."), Id(12, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string MenuScript { get; set; }

        /// <summary>
        /// Obsolete, replaced by <see cref="ReportCodeLevel"/>: still read from the security files saved by older versions, true gives at least the 'Sql' level. Never saved.
        /// </summary>
        [Obsolete("Use ReportCodeLevel: SqlModel = true is ReportCodeLevel.Sql")]
        public bool SqlModel
        {
            get { return ReportCodeLevel >= ReportCodeLevel.Sql; }
            set { if (value && ReportCodeLevel < ReportCodeLevel.Sql) ReportCodeLevel = ReportCodeLevel.Sql; }
        }
        /// <summary>
        /// SqlModel is never serialized, ReportCodeLevel is saved instead
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSqlModel() { return false; }

        /// <summary>
        /// The code a user of the group can write in the reports he saves (Web Report Server, AI Agents): 'Metadata' (no SQL, no script), 'Sql' (custom SQL, SQL models, restriction expressions, raw SQL queries of the AI tools) or 'Scripts' (also Razor scripts). The level of a user is the highest level of his groups. Existing reports can always be executed, the level is checked only when a report is written.
        /// </summary>
#if WINDOWS
        [Category("Tools Security"), DisplayName("\t\t\tReport code level"), Description("The code a user of the group can write in the reports he saves with the Web Report Server or the AI Agents: 'Metadata only' (no SQL, no script), 'Metadata and SQL' (custom SQL, SQL models, restriction expressions, and the raw SQL queries of the AI tools: dynamic filters set for security purpose are then not applied) or 'Metadata, SQL and scripts' (also Razor scripts, connections, tasks, table templates and view parameters rendered as code). The level of a user is the highest level of his groups (it replaces the former 'SQL models' option: enabled is 'Metadata and SQL'). Content already saved in a report is kept and existing reports can always be executed: the level is checked only for new or modified content when a report is written (AI tools, upload)."), Id(1, 4)]
        [TypeConverter(typeof(NamedEnumConverter))]
        [DefaultValue(ReportCodeLevel.Metadata)]
#endif
        public ReportCodeLevel ReportCodeLevel { get; set; } = ReportCodeLevel.Metadata;

        /// <summary>
        /// For the AI Tools: The data sources (identified by their GUID) that the AI tools can access for this group. If the list is empty, all data sources are allowed.
        /// </summary>
#if WINDOWS
        [Category("Tools Security"), DisplayName("\t\tAI tools data sources"), Description("The data sources that the AI tools can access for this group. If the list is empty, all data sources are allowed."), Id(2, 4)]
        [Editor(typeof(SecurityDataSourcesEditor), typeof(UITypeEditor))]
#endif
        public List<string> DataSourceGUIDs { get; set; } = new List<string>();
        /// <summary>
        /// Serialize DataSourceGUIDs only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeDataSourceGUIDs() { return DataSourceGUIDs.Count > 0; }

        /// <summary>
        /// For the AI Tools: The output devices (identified by their GUID) that the AI tools can use for this group (e.g. to configure email or file server outputs). If the list is empty, all output devices are allowed.
        /// </summary>
#if WINDOWS
        [Category("Tools Security"), DisplayName("\tAI tools output devices"), Description("The output devices that the AI tools and the web schedules can use for this group (e.g. to configure email or file server outputs). If the list is empty, all output devices are allowed."), Id(3, 4)]
        [Editor(typeof(SecurityDevicesEditor), typeof(UITypeEditor))]
#endif
        public List<string> OutputDeviceGUIDs { get; set; } = new List<string>();
        /// <summary>
        /// Serialize OutputDeviceGUIDs only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeOutputDeviceGUIDs() { return OutputDeviceGUIDs.Count > 0; }

        /// <summary>
        /// Weight to select the default group when a user belongs to several groups. The options of the group having the highest weight are applied to the user.
        /// </summary>
#if WINDOWS
        [Category("Options"), DisplayName("\t\t\tWeight"), Description("Weight to select the default group when a user belongs to several groups. The options of the group having the highest weight are applied to the user."), Id(1, 3)]
#endif
        public int Weight { get; set; } = 1;

        /// <summary>
        /// Web Report Server: If true, the user can see the detail of exceptions (error message and stack trace) in the Web Report Server.
        /// </summary>
#if WINDOWS
        [DefaultValue(false)]
        [Category("Options"), DisplayName("\t\tShow error detail"), Description("Web Report Server: If true, the user can see the detail of exceptions (error message and stack trace) in the Web Report Server."), Id(3, 3)]
#endif
        public bool ShowErrorDetail { get; set; } = false;

        /// <summary>
        /// Web Report Server: If true, the user can edit his profile (default culture, startup report, etc.).
        /// </summary>
#if WINDOWS
        [DefaultValue(true)]
        [Category("Options"), DisplayName("\t\tEdit profile"), Description("Web Report Server: If true, the user can edit his profile (default culture, startup report, etc.)."), Id(2, 3)]
#endif
        public bool EditProfile { get; set; } = true;

        /// <summary>
        /// Web Report Server: If true and if the user can edit his profile, he can choose the connection used by default for the data sources having several connections.
        /// </summary>
#if WINDOWS
        [DefaultValue(true)]
        [Category("Options"), DisplayName("\t\tChoose connections"), Description("Web Report Server: If true and if the user can edit his profile, he can choose in his profile the connection used for the data sources having several connections. Set it to false for the end users: they would see and could select every connection of the sources they can access."), Id(5, 3)]
#endif
        public bool EditConnections { get; set; } = true;

        /// <summary>
        /// Web Report Server: The GUIDs of the AI Agents assigned to users of this group. Leave empty to disable the AI Agent for this group.
        /// </summary>
#if WINDOWS
        [Category("AI Agents"), DisplayName("\tAI agents"), Description("Web Report Server: The AI Agents assigned to users of this group. Leave empty to disable the AI Agent for this group."), Id(1, 2)]
        [Editor(typeof(StringListEditor), typeof(UITypeEditor))]
#endif
        public List<string> AgentGUIDs { get; set; } = new List<string>();

        /// <summary>
        /// Web Report Server: If false, the users of this group have no access to the MCP server, even with agents of the channel MCP or Web and MCP: no tab 'MCP Access' in the profile, no access token, the MCP calls are refused. The web chat is not changed.
        /// </summary>
#if WINDOWS
        [DefaultValue(true)]
        [Category("AI Agents"), DisplayName("MCP access"), Description("Web Report Server: If false, the users of this group have no access to the MCP server, even with agents of the channel MCP or Web and MCP: no tab 'MCP Access' in the profile, no access token, the MCP calls are refused. The web chat is not changed."), Id(2, 2)]
#endif
        public bool McpAccess { get; set; } = true;
        /// <summary>
        /// Serialize AgentGUIDs only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeAgentGUIDs() { return AgentGUIDs.Count > 0; }

        /// <summary>
        /// The culture used for users belonging to the group. If empty, the default culture is used.
        /// </summary>
#if WINDOWS
        [Category("Default Options"), DisplayName("\tCulture"), Description("The culture used for users belonging to the group. If empty, the default culture is used."), Id(1, 5)]
        [TypeConverter(typeof(Seal.Forms.CultureInfoConverter))]
#endif
        public string Culture { get; set; }

        /// <summary>
        /// The logo file name used for to generate the reports. If empty, the default logo is used.
        /// </summary>
#if WINDOWS
        [Category("Options"), DisplayName("\tLogo file name"), Description("The logo file name used for to generate the reports. If empty, the default logo is used."), Id(4, 3)]
#endif
        public string LogoName { get; set; }
        /// <summary>
        /// Web Report Server: The action to take after the user logs in.
        /// </summary>
#if WINDOWS
        [DefaultValue(StartupOptions.None)]
        [TypeConverter(typeof(NamedEnumConverterNoDefault))]
        [Category("Default Options"), DisplayName("\tOn startup"), Description("Web Report Server: The action to take after the user logs in."), Id(3, 5)]
#endif
        public StartupOptions OnStartup { get; set; } = StartupOptions.None;

        /// <summary>
        /// Web Report Server: If the startup option is 'Execute a specific report', the relative report path to execute when the user logs in (e.g. '/Samples/40-Startup Report.srex').
        /// </summary>
#if WINDOWS
        [Category("Default Options"), DisplayName("\tReport executed on startup"), Description("Web Report Server: If the startup option is 'Execute a specific report', the relative report path to execute when the user logs in (e.g. '/Samples/40-Startup Report.srex')."), Id(4, 5)]
#endif
        public string StartupReport { get; set; }

        /// <summary>
        /// Web Report Server: Optional report name when the 'Report executed on startup' is set.).
        /// </summary>
#if WINDOWS
        [Category("Default Options"), DisplayName("\tReport name executed on startup"), Description("Web Report Server: Optional report name when the 'Report executed on startup' is set."), Id(5, 5)]
#endif
        public string StartupReportName { get; set; }

        /// <summary>
        /// Web Report Server: Define if reports are executed in a new window or in the same window by default.
        /// </summary>
#if WINDOWS
        [DefaultValue(ExecutionMode.NewWindow)]
        [TypeConverter(typeof(NamedEnumConverterNoDefault))]
        [Category("Default Options"), DisplayName("\tExecution mode"), Description("Web Report Server: Define if reports are executed in a new window or in the same window by default."), Id(2, 5)]
#endif
        public ExecutionMode ExecutionMode { get; set; } = ExecutionMode.NewWindow;
    }
}

