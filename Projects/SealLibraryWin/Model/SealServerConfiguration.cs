//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Xml;
using Seal.Helpers;
using System.Reflection;
using System.Globalization;
using Twilio.Rest.Trunking.V1;
using DocumentFormat.OpenXml.Vml;
using Seal.AI;


#if WINDOWS
using System.Drawing.Design;
using DynamicTypeDescriptor;
using Seal.Forms;
using System.Windows.Forms.Design;
using System.ComponentModel.Design;
#endif

namespace Seal.Model
{
    /// <summary>
    /// Main configuration of the Seal Server
    /// </summary>
#if WINDOWS
    [DefaultProperty("LogoName")] //First property of the editor, otherwise the property grid selects the first property by name (e.g. EncryptionWarning)
#endif
    public class SealServerConfiguration : RootComponent
    {
        /// <summary>
        /// Name of the repository security key used to encrypt the application key values
        /// </summary>
        public const string ApplicationKeysKeyName = "Application Keys";
        /// <summary>
        /// Default value of the repository security key used to encrypt the application key values
        /// </summary>
        public const string ApplicationKeysKeyValue = "1*çéàèüwien42feäöü!???**";

        /// <summary>
        /// Name of the repository security key used to encrypt the scheduler password
        /// </summary>
        public const string SchedulerPasswordKeyName = "Scheduler Password";
        /// <summary>
        /// Default value of the repository security key used to encrypt the scheduler password
        /// </summary>
        public const string SchedulerPasswordKeyValue = "eko934dj$$$12sdffwrkdk))";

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
                GetProperty("SchedulerMode").SetIsBrowsable(!ForPublication);
                GetProperty("TaskFolderName").SetIsBrowsable(!ForPublication);
                GetProperty("TaskFolderName").SetIsReadOnly(_schedulerMode != SchedulerMode.Windows);
                GetProperty("OuterProcess").SetIsBrowsable(!ForPublication);
                GetProperty("OuterProcess").SetIsReadOnly(_schedulerMode == SchedulerMode.Windows);
                GetProperty("ScheduleSequencerPath").SetIsBrowsable(!ForPublication);
                GetProperty("SchedulerUser").SetIsBrowsable(!ForPublication);
                GetProperty("SchedulerUser").SetIsReadOnly(_schedulerMode != SchedulerMode.Windows);
                GetProperty("ClearSchedulerPassword").SetIsBrowsable(!ForPublication);
                GetProperty("ClearSchedulerPassword").SetIsReadOnly(_schedulerMode != SchedulerMode.Windows);
                GetProperty("HighestPrivileges").SetIsBrowsable(!ForPublication);
                GetProperty("HighestPrivileges").SetIsReadOnly(_schedulerMode != SchedulerMode.Windows);

                GetProperty("DefaultCulture").SetIsBrowsable(!ForPublication);
                GetProperty("NumberGroupSeparator").SetIsBrowsable(!ForPublication);
                GetProperty("NumberDecimalSeparator").SetIsBrowsable(!ForPublication);
                GetProperty("DateSeparator").SetIsBrowsable(!ForPublication);
                GetProperty("TimeSeparator").SetIsBrowsable(!ForPublication);
                GetProperty("LogoName").SetIsBrowsable(!ForPublication);
                GetProperty("WebProductName").SetIsBrowsable(!ForPublication);
                GetProperty("WebProductInformation").SetIsBrowsable(!ForPublication);
                GetProperty("WebCopyright").SetIsBrowsable(!ForPublication);
                GetProperty("WebHelpLink").SetIsBrowsable(!ForPublication);
                GetProperty("WebCultures").SetIsBrowsable(!ForPublication);
                GetProperty("LogDays").SetIsBrowsable(!ForPublication);
                GetProperty("RecycleBinDays").SetIsBrowsable(!ForPublication);
                GetProperty("CsvSeparator").SetIsBrowsable(!ForPublication);
                GetProperty("NumericFormat").SetIsBrowsable(!ForPublication);
                GetProperty("DateTimeFormat").SetIsBrowsable(!ForPublication);
                GetProperty("AuditEnabled").SetIsBrowsable(!ForPublication);
                GetProperty("AuditSourceGUID").SetIsBrowsable(!ForPublication);
                GetProperty("AuditSourceGUID").SetIsReadOnly(!AuditEnabled);
                GetProperty("AuditScript").SetIsBrowsable(!ForPublication);
                GetProperty("AuditScript").SetIsReadOnly(!AuditEnabled);

                GetProperty("WebMainAdditionalScript").SetIsBrowsable(!ForPublication);
                GetProperty("WebSessionInitScript").SetIsBrowsable(!ForPublication);
                GetProperty("InitScript").SetIsBrowsable(!ForPublication);
                GetProperty("ReportCreationScript").SetIsBrowsable(!ForPublication);
                GetProperty("ScheduleCheckScript").SetIsBrowsable(!ForPublication);
                GetProperty("UploadCheckScript").SetIsBrowsable(!ForPublication);
                GetProperty("FeedbackScript").SetIsBrowsable(!ForPublication);
                GetProperty("RepositoryTranslationsScript").SetIsBrowsable(!ForPublication);
                GetProperty("IsLocal").SetIsBrowsable(!ForPublication);
                GetProperty("HostForPersonalFolder").SetIsBrowsable(!ForPublication);
                GetProperty("NotificationDeviceGUID").SetIsBrowsable(!ForPublication);
                GetProperty("CssFiles").SetIsBrowsable(!ForPublication);
                GetProperty("ScriptFiles").SetIsBrowsable(!ForPublication);
                GetProperty("WebCssFiles").SetIsBrowsable(!ForPublication);
                GetProperty("WebScriptFiles").SetIsBrowsable(!ForPublication); 
                GetProperty("AlternateTempDirectory").SetIsBrowsable(!ForPublication);
                GetProperty("EnableRazorCache").SetIsBrowsable(!ForPublication);
                GetProperty("EnableRazorScriptValidation").SetIsBrowsable(!ForPublication);
                GetProperty("RazorForbiddenTokens").SetIsBrowsable(!ForPublication);
                GetProperty("ReportFormats").SetIsBrowsable(!ForPublication);
                GetProperty("Variables").SetIsBrowsable(!ForPublication);

                GetProperty("EncryptionMode").SetIsBrowsable(!ForPublication);
                GetProperty("KeyValues").SetIsBrowsable(!ForPublication && EncryptionMode == EncryptionMode.Default);
                GetProperty("EncryptionWarning").SetIsBrowsable(!ForPublication && !string.IsNullOrEmpty(EncryptionWarning));
                GetProperty("CertificateThumbprint").SetIsBrowsable(!ForPublication && EncryptionMode == EncryptionMode.Certificate);
                GetProperty("CertificatePath").SetIsBrowsable(!ForPublication && EncryptionMode == EncryptionMode.Certificate);
                GetProperty("CertificatePasswordVariable").SetIsBrowsable(!ForPublication && EncryptionMode == EncryptionMode.Certificate);
                GetProperty("PreviousCertificates").SetIsBrowsable(!ForPublication && EncryptionMode == EncryptionMode.Certificate);
                GetProperty("ApplicationKeys").SetIsBrowsable(!ForPublication);

                GetProperty("WebApplicationPoolName").SetIsBrowsable(ForPublication);
                GetProperty("WebApplicationName").SetIsBrowsable(ForPublication);
                GetProperty("WebPublicationDirectory").SetIsBrowsable(ForPublication);

                GetProperty("DefaultCulture").SetDisplayName($"Culture (Default is '{CultureInfo.CurrentCulture.EnglishName}')");

                TypeDescriptor.Refresh(this);
            }
        }

        #endregion

#endif
        /// <summary>
        /// True if the configuration is used for Web Site publication on IIS
        /// </summary>
        [XmlIgnore]
        public bool ForPublication = false;

        /// <summary>
        /// The logo file name used by the report templates
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Logo file name"), Description("The logo file name used by the report templates. The file must be located in the Repository folder '<Repository Path>\\Views\\img' and in the \\img sub-folder of the Web publication directory. If empty, the Web Product Name is used as prefix."), Id(1, 1)]
        [DefaultValue("logo.svg")]
#endif
        public string LogoName { get; set; } = "logo.svg";

        /// <summary>
        /// True if a logo is defined and exists
        /// </summary>
        [XmlIgnore]
        public bool HasLogo
        {
            get
            {
                if (string.IsNullOrEmpty(LogoName)) return false;
                return File.Exists(LogoFilePath);
            }
        }

        /// <summary>
        /// Logo file path from the repository
        /// </summary>
        [XmlIgnore]
        public string LogoFilePath
        {
            get
            {
                return System.IO.Path.Combine(Repository.ViewImagesFolder, LogoName);
            }
        }

        /// <summary>
        /// Number of days of log files to keep in the repository 'Logs' subfolder. If 0, the log feature is disabled.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Log days to keep"), Description("Number of days of log files to keep in the repository 'Logs' subfolder. If 0, the log feature is disabled."), Id(6, 1)]
        [DefaultValue(30)]
#endif
        public int LogDays { get; set; } = 30;

        /// <summary>
        /// Number of days to keep deleted reports and files in each user's recycle bin ('BIN' sub-folder of the personal folder). Older items are purged automatically. If 0, items are kept forever (no automatic purge).
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Recycle bin days to keep"), Description("Number of days to keep deleted reports and files in each user's recycle bin ('BIN' sub-folder of the personal folder). Older items are purged automatically. If 0, items are kept forever (no automatic purge)."), Id(6, 1)]
        [DefaultValue(30)]
#endif
        public int RecycleBinDays { get; set; } = 30;

        /// <summary>
        /// The name of the product displayed on the Web site
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Web Product Name"), Description("The name of the product displayed on the Web site."), Id(7, 1)]
#endif
        public string WebProductName { get; set; } = "Seal Report";

        /// <summary>
        /// Optional text shown in the tooltip of the product name on the Web site, after the version. If empty, the license information is shown.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Web Product Information"), Description("Optional text shown in the tooltip of the product name on the Web site, after the version. If empty, the license information is shown."), Id(7, 1)]
        [Editor(typeof(MultilineStringEditor), typeof(UITypeEditor))]
#endif
        public string WebProductInformation { get; set; }

        /// <summary>
        /// Optional name of the copyright holder shown in the footer of the Web site ('Copyright © year name. All Rights Reserved'). If empty, 'Seal Report' is used.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Web Copyright"), Description("Optional name of the copyright holder shown in the footer of the Web site ('Copyright © year name. All Rights Reserved'). If empty, 'Seal Report' is used."), Id(7, 1)]
#endif
        public string WebCopyright { get; set; }

        /// <summary>
        /// Optional Help link for the Web Report Server: a URL, or the path of a file relative to the repository folder (e.g. 'Settings\Help.pdf') served to the authenticated users
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Web Help Link"), Description("Optional Help link for the Web Report Server: a URL, or the path of a file relative to the repository folder (e.g. 'Settings\\Help.pdf') served to the authenticated users."), Id(7, 1)]
#endif
        public string WebHelpLink { get; set; }

        /// <summary>
        /// List of cultures available in the user profile of the Web Report Server. If nothing is selected, the translation cultures installed in the repository are proposed by default.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Web Cultures"), Description("List of cultures available in the user profile of the Web Report Server. If nothing is selected, the translation cultures installed in the repository are proposed by default."), Id(8, 1)]
        [Editor(typeof(StringListEditor), typeof(UITypeEditor))]
#endif
        public List<string> WebCultures { get; set; } = new List<string>();
        /// <summary>
        /// Xml serialization helper: serialize WebCultures only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeWebCultures() { return WebCultures.Count > 0; }

        /// <summary>
        /// If true, the programs will not access to Internet for external resources. All JavaScript's will be loaded locally (no use of CDN path).
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Server is local (No internet)"), Description("If true, the programs will not access to Internet for external resources. All JavaScript's will be loaded locally (no use of CDN path)."), Id(9, 1)]
        [DefaultValue(true)]
#endif
        public bool IsLocal { get; set; } = true;

        /// <summary>
        /// If true, the User Personal Folder (located in the 'SpecialFolders\\Personal' repository sub-folder) containing the profile and personal files is built with the host name. This allows multiple Web sites on the same installation.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Use host name for Personal Folder"), Description("If true, the User Personal Folder (located in the 'SpecialFolders\\Personal' repository sub-folder) containing the profile and personal files is built with the host name. This allows multiple Web sites on the same installation."), Id(10, 1)]
        [DefaultValue(false)]
#endif
        public bool HostForPersonalFolder { get; set; } = false;

        /// <summary>
        /// GUID of the email device used to send the notifications (e.g. error of a schedule, 2FA codes, password reset). If empty,
        /// the first email device having 'Used for notification' set is used, else the first email device, in the alphabetical
        /// order of the file names.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Notification Email Device"), Description("The email device used to send the notifications (e.g. error of a schedule, two-factor authentication codes, password reset). If not set, the first email device having 'Used for notification' set is used, else the first email device, in the alphabetical order of the file names."), Id(11, 1)]
        [TypeConverter(typeof(NotificationDeviceConverter))]
        [DefaultValue("")]
#endif
        public string NotificationDeviceGUID { get; set; } = "";
        /// <summary>
        /// Xml serialization helper: serialize NotificationDeviceGUID only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeNotificationDeviceGUID() { return !string.IsNullOrEmpty(NotificationDeviceGUID); }

        /// <summary>
        /// Additional CSS files to be included in the HTML report result. One per line or separated by semi-column.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("CSS Files"), Description("Additional CSS files to be included in the HTML report result. One per line or separated by semi-column."), Id(12, 1)]
        [Editor(typeof(MultilineStringEditor), typeof(UITypeEditor))]
#endif
        public string CssFiles { get; set; } = "";

        /// <summary>
        /// Additional CSS files to be included in the Web Report Server application. One per line or separated by semi-column.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Web CSS Files"), Description("Additional CSS files to be included in the Web Report Server application. One per line or separated by semi-column."), Id(14, 1)]
        [Editor(typeof(MultilineStringEditor), typeof(UITypeEditor))]
#endif
        public string WebCssFiles { get; set; } = "";

        /// <summary>
        /// Additional JavaScript files to be included in the HTML report result. One per line or separated by semi-column.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("JavaScript Files"), Description("Additional Script files to be included in the HTML report result. One per line or separated by semi-column."), Id(15, 1)]
        [Editor(typeof(MultilineStringEditor), typeof(UITypeEditor))]
#endif
        public string ScriptFiles { get; set; } = null;

        /// <summary>
        /// Additional JavaScript files to be included in the Web Report Server application. One per line or separated by semi-column.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Web JavaScript Files"), Description("Additional JavaScript files to be included in the Web Report Server application. One per line or separated by semi-column."), Id(16, 1)]
        [Editor(typeof(MultilineStringEditor), typeof(UITypeEditor))]
#endif
        public string WebScriptFiles { get; set; } = null;

        /// <summary>
        /// If set, the directory is used instead of the standard Temp directory for compiling Razor Scripts and generating report results.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Alternate Temp Directory"), Description("If set, the directory is used instead of the standard Temp directory for compiling Razor Scripts and generating report results. The string can contain the keyword " + Repository.SealRepositoryKeyword + " to specify the repository root folder (e.g. '%SEALREPOSITORY%\\Temp')."), Id(20, 1)]
#endif
        public string AlternateTempDirectory { get; set; } = null;

        /// <summary>
        /// If true, standard razor script used for templates (Views, Tables, Tasks and Security Providers) are compiled and stored in the 'Assemblies\\RazorCache' repository folder. This speed-up the application start-up.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Enable Razor Cache"), Description("If true, standard razor script used for templates (Views, Tables, Tasks and Security Providers) are compiled and stored in the 'Assemblies\\RazorCache' repository folder. This speed-up the application start-up."), Id(21, 1)]
        [DefaultValue(true)]
#endif
        public bool EnableRazorCache { get; set; } = true;
        /// <summary>
        /// Xml serialization helper: serialize EnableRazorCache only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeEnableRazorCache() { return !EnableRazorCache; }

        /// <summary>
        /// If true, Razor scripts are checked against a deny-list of API tokens before compilation (defense-in-depth). Disabled by default as scripts may legitimately use file/process/reflection APIs. The primary control remains restricting who can edit scripts.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Enable Razor Script Validation"), Description("If true, Razor scripts are checked against a deny-list of API tokens before compilation (defense-in-depth). Disabled by default as scripts may legitimately use file/process/reflection APIs. The tokens can be set with 'Razor Forbidden Tokens'; if none are set, a conservative built-in starter list is used."), Id(24, 1)]
        [DefaultValue(false)]
#endif
        public bool EnableRazorScriptValidation { get; set; } = false;
        /// <summary>
        /// Xml serialization helper: serialize EnableRazorScriptValidation only if true
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeEnableRazorScriptValidation() { return EnableRazorScriptValidation; }

        /// <summary>
        /// Case-insensitive substrings forbidden in Razor scripts when 'Enable Razor Script Validation' is true, one per line. Lines starting with // are ignored. If empty, a conservative built-in starter list is used.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Razor Forbidden Tokens"), Description("Case-insensitive substrings forbidden in Razor scripts when 'Enable Razor Script Validation' is true, one per line (lines starting with // are ignored). If empty, a conservative built-in starter list is used (Process.Start, Assembly.Load, Marshal, etc.)."), Id(25, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Metadata)]
        public string RazorForbiddenTokens { get; set; } = "";
        /// <summary>
        /// Xml serialization helper: serialize RazorForbiddenTokens only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeRazorForbiddenTokens() { return !string.IsNullOrEmpty(RazorForbiddenTokens); }

        /// <summary>
        /// List of report format allowed in view result. If empty, all formats are taken.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Result Report Formats"), Description("List of report format allowed in view result. If empty, all formats are taken."), Id(23, 1)]
        [Editor(typeof(StringListEditor), typeof(UITypeEditor))]
#endif
        public List<string> ReportFormats { get; set; } = new List<string>();
        /// <summary>
        /// Xml serialization helper: serialize ReportFormats only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeReportFormats() { return ReportFormats.Count > 0; }

        /// <summary>
        /// Named values of the installation (e.g. folder paths) used in scripts and dynamic assemblies with the Repository.GetVariable("Name") method, and in folder paths, task parameters and connection strings with the keyword '%VAR:Name%'. Values are not encrypted: use the Application keys for secrets.
        /// </summary>
#if WINDOWS
        [Category("Server Settings"), DisplayName("Variables"), Description("Named values of the installation (e.g. folder paths) used in scripts and dynamic assemblies with the Repository.GetVariable(\"Name\") method, and in folder paths, task parameters and connection strings with the keyword '%VAR:Name%'. A value can contain the keyword " + Repository.SealRepositoryKeyword + " and environment variables (e.g. '%USERPROFILE%'). Values are not encrypted: use the 'Application keys and passwords' for secrets."), Id(26, 1)]
#endif
        public List<KeyValue> Variables { get; set; } = new List<KeyValue>();
        /// <summary>
        /// Xml serialization helper: serialize Variables only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeVariables() { return Variables.Count > 0; }


        SchedulerMode _schedulerMode = SchedulerMode.Windows;
        /// <summary>
        /// How the Report Scheduler is started on the server. Windows Task Scheduler (Windows only), Windows Service (Windows only, requires the service installation) or Worker (All platforms), Web Server (All platforms, requires to keep the Web Server up).
        /// </summary>
#if WINDOWS
        [Category("Report Scheduler Settings"), DisplayName("Report Scheduler Mode"), Description("How the Report Scheduler is started on the server. Windows Task Scheduler (Windows only), Windows Service (Windows only, requires the service installation) or Worker (All platforms), Web Server (All platforms, requires to keep the Web Server up)."), Id(2, 2)]
        [DefaultValue(SchedulerMode.Windows)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public SchedulerMode SchedulerMode
        {
            get
            {
                return _schedulerMode;
            }
            set
            {
                _schedulerMode = value;
#if WINDOWS
                UpdateEditor();
#endif
            }
        }

        /// <summary>
        /// Name of the Task Scheduler folder containing the schedules of the reports if the Windows Task Scheduler is used
        /// </summary>
#if WINDOWS
        [Category("Report Scheduler Settings"), DisplayName("Task Folder Name"), Description("Name of the Task Scheduler folder containing the schedules of the reports if the Windows Task Scheduler is used. Warning: Changing this name will affect all existing schedules !"), Id(3, 2)]
#endif
        public string TaskFolderName { get; set; } = Repository.SealRootProductName + " Report";


        const string DefaultScheduleSequencerPath = "System/800 Schedule - Sequencer.srex";
        /// <summary>
        /// Path of the Schedule Sequencer report.
        /// </summary>
#if WINDOWS
        [Category("Report Scheduler Settings"), DisplayName("Schedule Sequencer"), Description("Path of the Schedule Sequencer report"), Id(4, 2)]
        [DefaultValue(DefaultScheduleSequencerPath)]
#endif
        public string ScheduleSequencerPath { get; set; } = DefaultScheduleSequencerPath;
        /// <summary>
        /// Xml serialization helper: serialize ScheduleSequencerPath only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeScheduleSequencerPath() { return ScheduleSequencerPath != DefaultScheduleSequencerPath; }


        /// <summary>
        /// If true and the scheduler in executed in Service, Worker or Web Server, schedules is executed in an outer process forked by the initiator process. If false, the schedule is executed in a dedicated thread of the initiator.
        /// </summary>
#if WINDOWS
        [Category("Report Scheduler Settings"), DisplayName("Execute in Outer Process"), Description("If true and the scheduler in executed in Service, Worker or Web Server, schedules are executed in an outer process (SealTaskScheduler) forked by the initiator process. If false, the schedule is executed in a dedicated thread of the initiator."), Id(4, 2)]
        [DefaultValue(true)]
#endif
        public bool OuterProcess { get; set; } = true;

        /// <summary>
        /// Scheduler User
        /// </summary>
#if WINDOWS
        [DisplayName("Scheduler User Name"), Description("User name used to configure tasks in the Windows Task Scheduler. If empty, the SYSTEM user account is used."), Category("Report Scheduler Settings"), Id(5, 2)]
#endif
        public string SchedulerUser { get; set; }
        /// <summary>
        /// Xml serialization helper: serialize SchedulerUser only if a password is set
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSchedulerUser() { return !string.IsNullOrEmpty(SchedulerPassword); }

        /// <summary>
        /// Scheduler Password
        /// </summary>
        public string SchedulerPassword { get; set; }
        /// <summary>
        /// Xml serialization helper: serialize SchedulerPassword only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSchedulerPassword() { return !string.IsNullOrEmpty(SchedulerPassword); }

        /// <summary>
        /// Scheduler Password in clear text
        /// </summary>
#if WINDOWS
        [DisplayName("Scheduler User Password"), PasswordPropertyText(true), Description("Password used to configure task in the Windows Task Scheduler."), Category("Report Scheduler Settings"), Id(6, 2)]
#endif
        [XmlIgnore]
        public string ClearSchedulerPassword
        {
            get
            {
                try
                {
                    return Repository.DecryptValue(SchedulerPassword, SchedulerPasswordKeyName);
                }
                catch (Exception ex)
                {
                    Helper.WriteLogException("ClearSchedulerPassword get", ex);
                    return SchedulerPassword;
                }
            }
            set
            {
                try
                {
                    SchedulerPassword = Repository.EncryptValue(value, SchedulerPasswordKeyName);
                }
                catch (Exception ex)
                {
                    Helper.WriteLogException("ClearSchedulerPassword set", ex);
                    TypeDescriptor.Refresh(this);
                    //The clear value is never stored in the file
                    throw new Exception("Unable to encrypt the value: " + ex.Message, ex);
                }
            }
        }

        /// <summary>
        /// If true, the task for Windows Task scheduler is run with highest privileges.
        /// </summary>
#if WINDOWS
        [Category("Report Scheduler Settings"), DisplayName("Run with Highest Privileges"), Description("If true, the task for Windows Task scheduler is run with highest privileges."), Id(7, 2)]
        [DefaultValue(true)]
#endif
        public bool HighestPrivileges { get; set; } = true;



        bool _auditEnabled = false;
        /// <summary>
        /// If true, the Audit script is executed for the following events: login, logout, report execution and management, folder management, file management.
        /// </summary>
#if WINDOWS
        [Category("Audit Settings"), DisplayName("Audit Enabled"), Description("If true, the Audit script is executed for the following events: login, logout, report execution and management, folder management, file management."), Id(2, 4)]
        [DefaultValue(false)]
#endif
        public bool AuditEnabled
        {
            get
            {
                return _auditEnabled;
            }
            set
            {
                _auditEnabled = value;
#if WINDOWS
                UpdateEditor();
#endif
            }
        }

        /// <summary>
        /// GUID of the data source where the default audit implementation inserts its records (table sr_audit). If empty, the
        /// first data source whose name starts with 'Audit' is used, in the alphabetical order of the names.
        /// </summary>
#if WINDOWS
        [Category("Audit Settings"), DisplayName("Audit Data Source"), Description("The data source where the default audit implementation inserts its records (table 'sr_audit'). If not set, the first data source whose name starts with 'Audit' is used, in the alphabetical order of the names."), Id(3, 4)]
        [TypeConverter(typeof(AuditSourceConverter))]
        [DefaultValue("")]
#endif
        public string AuditSourceGUID { get; set; } = "";
        /// <summary>
        /// Xml serialization helper: serialize AuditSourceGUID only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeAuditSourceGUID() { return !string.IsNullOrEmpty(AuditSourceGUID); }

        /// <summary>
        /// If set, the script is executed to log events. The default implementation is to insert a record into a database table.
        /// </summary>
#if WINDOWS
        [Category("Audit Settings"), DisplayName("Audit Script"), Description("If set, the script is executed to log events. The default implementation is to insert a record into a database table."), Id(4, 4)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string AuditScript { get; set; } = null;

        /// <summary>
        /// If set, the script is executed and the result is added at the end of the Main result page. This may be used to inject dynamic javascripts.
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Web Server Main Additional Script"), Description("If set, the script is executed and the string result is added at the end of the Main result page. This may be used to inject dynamic javascripts."), Id(3, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string WebMainAdditionalScript { get; set; } = null;

        /// <summary>
        /// If set, the script is executed when a Web Server Session is started.
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Web Server Session Init Script"), Description("If set, the script is executed when a Web Server Session is started."), Id(4, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string WebSessionInitScript { get; set; } = null;

        /// <summary>
        /// If set, the script is executed when a report is initialized for an execution. Default values for report execution can be set here.
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Report Execution Init Script"), Description("If set, the script is executed when a report is initialized for an execution. Default values for report execution can be set here."), Id(5, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string InitScript { get; set; } = null;

        /// <summary>
        /// If set, the script is executed when a new report is created. Default values for report creation can be set here.
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Report Creation Script"), Description("If set, the script is executed when a new report is created. Default values for report creation can be set here."), Id(6, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string ReportCreationScript { get; set; } = null;

        /// <summary>
        /// Optional script that limits the schedules: executed with a ScheduleCheck when a schedule is saved (web or AI tool), before each scheduled execution and when a web schedule is executed by its owner. The script sets check.Refusal to refuse: the schedule is not saved, or the execution is skipped and the schedule stays enabled. When a new web schedule is prepared in the Web Report Server (moment New), the script can change its default values and set check.LinkLabel, the label of the link of the outputs panel.
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Schedule Check Script"), Description("Optional script that limits the schedules: executed with a ScheduleCheck when a schedule is saved (web or AI tool), before each scheduled execution and when a web schedule is executed by its owner. The script sets check.Refusal to refuse: the schedule is not saved, or the execution is skipped and the schedule stays enabled. When a new web schedule is prepared in the Web Report Server (moment New), the script can change its default values and set check.LinkLabel, the label of the link of the outputs panel."), Id(7, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string ScheduleCheckScript { get; set; } = null;

        /// <summary>
        /// Optional script that checks a file uploaded in a repository folder from the Web Report Server, before it is written: executed with an UploadCheck (user, folder, file name, size, first bytes). The script sets check.Refusal to refuse the file: nothing is written and the message is shown. An error of the script refuses the file.
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Upload Check Script"), Description("Optional script that checks a file uploaded in a repository folder from the Web Report Server, before it is written: executed with an UploadCheck (user, folder, file name, size, first bytes). The script sets check.Refusal to refuse the file: nothing is written and the message is shown. An error of the script refuses the file."), Id(10, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string UploadCheckScript { get; set; } = null;

        /// <summary>
        /// Execute the 'Upload Check Script' and returns the reason of the refusal, null if the file is accepted. An error of the script refuses the file (logged).
        /// </summary>
        public string CheckUpload(UploadCheck check)
        {
            if (string.IsNullOrEmpty(UploadCheckScript)) return null;
            if (check.Security == null) check.Security = Repository?.Security;
            try
            {
                RazorHelper.CompileExecute(UploadCheckScript, check);
                return string.IsNullOrEmpty(check.Refusal) ? null : check.Refusal;
            }
            catch (Exception ex)
            {
                Helper.WriteLogException($"Error in the Upload Check Script for the file '{check.FileName}' in '{check.FolderPath}'", ex);
                return Repository?.TranslateWeb("The file cannot be uploaded.") ?? "The file cannot be uploaded.";
            }
        }

        /// <summary>
        /// Optional script that receives the feedbacks sent by the users (guests included) on a report result from the Web Report Server: executed with a ReportFeedback holding the values typed (kind, text, expected value...) and the context of the result (report, restrictions, rows, user). The script stores or forwards the feedback, it may set feedback.Refusal to refuse it and feedback.Reply to change the message shown. If the script is empty, the feedback button is not shown.
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Report Feedback Script"), Description("Optional script that receives the feedbacks sent by the users (guests included) on a report result from the Web Report Server: executed with a ReportFeedback holding the values typed (kind, text, expected value...) and the context of the result (report, restrictions, rows, user). The script stores or forwards the feedback, it may set feedback.Refusal to refuse it and feedback.Reply to change the message shown. If the script is empty, the feedback button is not shown."), Id(9, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string FeedbackScript { get; set; } = null;

        /// <summary>
        /// True if the feedbacks are enabled: the 'Report Feedback Script' is not empty
        /// </summary>
        [XmlIgnore]
        public bool FeedbackEnabled
        {
            get { return !string.IsNullOrWhiteSpace(FeedbackScript); }
        }

        /// <summary>
        /// Execute the 'Report Feedback Script' for a feedback and audit it. Returns the reason of the refusal, null if the feedback is accepted.
        /// An error of the script is logged and refuses the feedback with a generic message.
        /// </summary>
        public string ProcessFeedback(ReportFeedback feedback)
        {
            if (!FeedbackEnabled) return "Feedbacks are not enabled.";
            if (Repository != null) feedback.Security = Repository.Security;
            try
            {
                RazorHelper.CompileExecute(FeedbackScript, feedback);
            }
            catch (Exception ex)
            {
                Helper.WriteLogException($"Error in the Report Feedback Script for the report '{feedback.ReportPath}'", ex);
                feedback.Refusal = Repository?.TranslateWeb("Sorry, your feedback could not be sent.") ?? "Sorry, your feedback could not be sent.";
            }
            Audit.LogReportFeedbackAudit(feedback);
            return string.IsNullOrEmpty(feedback.Refusal) ? null : feedback.Refusal;
        }

        /// <summary>
        /// Execute the 'Schedule Check Script' and returns the reason of the refusal, null if the schedule is accepted. An error of the script refuses the schedule (logged).
        /// </summary>
        public string CheckSchedule(Report report, SealSchedule schedule, ScheduleCheckMoment moment, SecurityUser user = null, bool isNew = false)
        {
            if (string.IsNullOrEmpty(ScheduleCheckScript)) return null;
            var check = new ScheduleCheck() { Security = Repository?.Security, Report = report, Schedule = schedule, Moment = moment, User = user, IsNew = isNew };
            try
            {
                RazorHelper.CompileExecute(ScheduleCheckScript, check);
                return string.IsNullOrEmpty(check.Refusal) ? null : check.Refusal;
            }
            catch (Exception ex)
            {
                var message = $"Error in the Schedule Check Script for the report '{report?.FilePath}': {ex.Message}";
                Helper.WriteLogEntryScheduler(System.Diagnostics.EventLogEntryType.Error, message);
                return message;
            }
        }

        /// <summary>
        /// Execute the 'Schedule Check Script' at the moment New: the script can change the default values of the new web schedule and set the label of the link.
        /// Returns the check (its Refusal is ignored); an error of the script keeps the default values (logged).
        /// </summary>
        public ScheduleCheck PrepareNewSchedule(Report report, SealSchedule schedule, SecurityUser user)
        {
            var check = new ScheduleCheck() { Security = Repository?.Security, Report = report, Schedule = schedule, Moment = ScheduleCheckMoment.New, User = user, IsNew = true };
            if (string.IsNullOrEmpty(ScheduleCheckScript)) return check;
            try
            {
                RazorHelper.CompileExecute(ScheduleCheckScript, check);
            }
            catch (Exception ex)
            {
                Helper.WriteLogEntryScheduler(System.Diagnostics.EventLogEntryType.Error, $"Error in the Schedule Check Script (new schedule) for the report '{report?.FilePath}': {ex.Message}");
                check.LinkLabel = null;
            }
            check.Refusal = null;
            return check;
        }

        /// <summary>
        /// If set, the script is executed when the repository translations are loaded. This allows to load dynamically translations from a database or any source.
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("\tRepository Translations Script"), Description("If set, the script is executed when the repository translations are loaded. This allows to load dynamically translations from a database or any source."), Id(8, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string RepositoryTranslationsScript { get; set; } = null;

        EncryptionMode _encryptionMode = EncryptionMode.Default;
        /// <summary>
        /// Storage and encryption mode of encryption keys used for Passwords, SendGrid Keys and Application Keys/Passwords. Default: the keys are in this configuration file. Certificate: the values are encrypted with a certificate (Windows store or PFX/PEM file) whose private key stays outside of the repository, recommended for production. If Machine RSA Container is chosen, only the users of the machine will have access to the keys. If User RSA Container is chosen, only the Windows User will have access to the keys. After a change of mode, use 'Tools > Re-encrypt secrets' to encrypt the existing values with the new mode.
        /// </summary>
#if WINDOWS
        [DisplayName("Storage and encryption mode"), Description("Storage and encryption mode of encryption keys used for Passwords, SendGrid Keys and Application Keys/Passwords. Default: the keys are in this configuration file. Certificate: the values are encrypted with a certificate (Windows store or PFX/PEM file) whose private key stays outside of the repository, recommended for production. If Machine RSA Container is chosen, only the users of the machine will have access to the keys. If User RSA Container is chosen, only the Windows user will have access to the keys to decrypt the password. After a change of mode, use 'Tools > Re-encrypt secrets' to encrypt the existing values with the new mode."), Category("Server Keys"), Id(1, 7)]
        [DefaultValue(EncryptionMode.Default)]
        [TypeConverter(typeof(EncryptionModeConverter))]
#endif
        public EncryptionMode EncryptionMode
        {
            get
            {
                return _encryptionMode;
            }
            set
            {
                _encryptionMode = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// Certificate mode: thumbprint of the certificate in the Windows store 'Local Machine\Personal' (or 'Current User\Personal').
        /// </summary>
#if WINDOWS
        [DisplayName("Certificate"), Description("Certificate mode: certificate of the Windows store 'Local Machine\\Personal' (or 'Current User\\Personal') identified by its thumbprint. The accounts executing the Web Report Server and the schedules must have the right to read its private key (certlm.msc: Manage Private Keys). Leave it empty to use a certificate file."), Category("Server Keys"), Id(2, 7)]
        [TypeConverter(typeof(CertificateConverter))]
        [DefaultValue("")]
#endif
        public string CertificateThumbprint { get; set; } = "";
        /// <summary>
        /// Serialize CertificateThumbprint only if set
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeCertificateThumbprint() { return !string.IsNullOrEmpty(CertificateThumbprint); }

        /// <summary>
        /// Certificate mode: path of a PFX or PEM certificate file, used if no thumbprint is set (e.g. on Linux).
        /// </summary>
#if WINDOWS
        [DisplayName("Certificate file"), Description("Certificate mode: path of a PFX file (.pfx, .p12) or of a PEM file (.pem, .crt, .cer with the private key in the same file or in a .key file of the same name), used if no certificate of the Windows store is set (e.g. on Linux). The file must be located outside of the repository and protected by the rights of the system (only the accounts executing Seal can read it). A file without private key can only encrypt."), Category("Server Keys"), Id(3, 7)]
        [DefaultValue("")]
#endif
        public string CertificatePath { get; set; } = "";
        /// <summary>
        /// Serialize CertificatePath only if set
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeCertificatePath() { return !string.IsNullOrEmpty(CertificatePath); }

        /// <summary>
        /// Certificate mode: name of the environment variable holding the password of the PFX file.
        /// </summary>
#if WINDOWS
        [DisplayName("Certificate password variable"), Description("Certificate mode: name of the environment variable holding the password of the PFX certificate file. The password itself is never stored in the configuration."), Category("Server Keys"), Id(4, 7)]
        [DefaultValue("")]
#endif
        public string CertificatePasswordVariable { get; set; } = "";
        /// <summary>
        /// Serialize CertificatePasswordVariable only if set
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeCertificatePasswordVariable() { return !string.IsNullOrEmpty(CertificatePasswordVariable); }

        /// <summary>
        /// Certificate mode: thumbprints or file paths of the previous certificates (one per line), used only to decrypt the values encrypted before a change of certificate.
        /// </summary>
#if WINDOWS
        [DisplayName("Previous certificates"), Description("Certificate mode: thumbprints (Windows store) or file paths of the previous certificates, one per line. They are used only to decrypt the values encrypted before a change of certificate: execute 'Tools > Re-encrypt secrets', then remove them."), Category("Server Keys"), Id(5, 7)]
        [Editor(typeof(MultilineStringEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        public string PreviousCertificates { get; set; } = "";
        /// <summary>
        /// Serialize PreviousCertificates only if set
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializePreviousCertificates() { return !string.IsNullOrEmpty(PreviousCertificates); }

        List<KeyValue> _keyValues = new List<KeyValue>();
        /// <summary>
        /// If default mode is chosen, the key values used by the server for different operations (e.g. for encrypting/decrypting connection password, SMTP or FTP passwords).
        /// </summary>
#if WINDOWS
        [DisplayName("Key values"), Description("If default mode is chosen, the key values used by the server for different operations (e.g. for encrypting/decrypting Connection password, SMTP or FTP passwords)."), Category("Server Keys"), Id(6, 7)]
        [DefaultValue(false)]
#endif
        public List<KeyValue> KeyValues
        {
            get
            {
                return _keyValues;
            }
            set { _keyValues = value; }
        }

 #if WINDOWS
        [DisplayName("Application keys and passwords"), Description("Keys or passwords used in the application (e.g. keys used in scripts in reports and tasks using the Repository.GetApplicationKey(\"KeyName\") method). Values are encrypted using the encryption mode defined above."), Category("Server Keys"), Id(7, 7)]
#endif       
        /// <summary>
        /// Keys or passwords used in the application (report and tasks). Values are encrypted using the encryption mode.
        /// </summary>
        public List<KeyValue> ApplicationKeys { get; set; } = new List<KeyValue>();

        /// <summary>
        /// The name of the culture used for the user session. It defines the language and the number and date formats. If not specified, the current culture of the server is used.
        /// </summary>
#if WINDOWS
        [Category("Formats"), DisplayName("Culture"), Description("The name of the culture used for the user session. It defines the language and the number and date formats. If not specified, the current culture of the server is used."), Id(2, 4)]
        [TypeConverter(typeof(Forms.CultureInfoConverter))]
#endif
        public string DefaultCulture { get; set; } = "";

        /// <summary>
        /// The numeric format used for numeric column having the default format
        /// </summary>
#if WINDOWS
        [Category("Formats"), DisplayName("Numeric Format"), Description("The numeric format used for numeric column having the default format."), Id(3, 4)]
        [TypeConverter(typeof(CustomFormatConverter))]
        [DefaultValue("N0")]
#endif
        public string NumericFormat { get; set; } = "N0";

        /// <summary>
        /// The date time format used for date time column having the default format
        /// </summary>
#if WINDOWS
        [Category("Formats"), DisplayName("Date Time Format"), Description("The date time format used for date time column having the default format."), Id(4, 4)]
        [TypeConverter(typeof(CustomFormatConverter))]
        [DefaultValue("d")]
#endif
        public string DateTimeFormat { get; set; } = "d";

        /// <summary>
        /// If set, overrides the Group Separator for numbers of the current culture
        /// </summary>
#if WINDOWS
        [Category("Formats"), DisplayName("Number Group Separator"), Description("If set, overrides the Group Separator for numbers of the current culture."), Id(5, 4)]
#endif
        public string NumberGroupSeparator { get; set; } = null;

        /// <summary>
        /// If set, overrides the Decimal Separator for numbers of the current culture
        /// </summary>
#if WINDOWS
        [Category("Formats"), DisplayName("Number Decimal Separator"), Description("If set, overrides the Decimal Separator for numbers of the current culture."), Id(6, 4)]
#endif
        public string NumberDecimalSeparator { get; set; } = null;

        /// <summary>
        /// If set, overrides the Date Separator for dates of the current culture
        /// </summary>
#if WINDOWS
        [Category("Formats"), DisplayName("Date Separator"), Description("If set, overrides the Date Separator for dates of the current culture."), Id(7, 4)]
#endif
        public string DateSeparator { get; set; } = null;

        /// <summary>
        /// If set, overrides the Time Separator for times of the current culture
        /// </summary>
#if WINDOWS
        [Category("Formats"), DisplayName("Time Separator"), Description("If set, overrides the Time Separator for times of the current culture."), Id(8, 4)]
#endif
        public string TimeSeparator { get; set; } = null;

        /// <summary>
        /// If not specified in the report, separator used for the CSV template
        /// </summary>
#if WINDOWS
        [Category("Formats"), DisplayName("CSV Separator"), Description("If not specified in the report, separator used for the CSV template. If empty, the separator of the user culture is used."), Id(9, 4)]
#endif
        public string CsvSeparator { get; set; } = "";

        /// <summary>
        /// The name of the IIS Web application. Use '/' to publish on 'Default Web Site'
        /// </summary>
#if WINDOWS
        [Category("Web Server IIS Publication"), DisplayName("Application Name"), Description("The name of the IIS Web application. Use '/' to publish on 'Default Web Site'."), Id(2, 4)]
#endif
        public string WebApplicationName { get; set; } = "/Seal";

        /// <summary>
        /// The name of the IIS Application pool used by the web application
        /// </summary>
#if WINDOWS
        [Category("Web Server IIS Publication"), DisplayName("Application Pool Name"), Description("The name of the IIS Application pool used by the web application."), Id(3, 4)]
#endif
        public string WebApplicationPoolName { get; set; } = Repository.SealRootProductName + " Application Pool";

        /// <summary>
        /// The directory were the web site files are published
        /// </summary>
#if WINDOWS
        [Category("Web Server IIS Publication"), DisplayName("Publication Directory"), Description("The directory were the web site files are published."), Id(4, 4)]
        [EditorAttribute(typeof(FolderNameEditor), typeof(UITypeEditor))]
#endif
        public string WebPublicationDirectory { get; set; } = "";

        //Set by the server manager...
        string _installationDirectory = "";
        /// <summary>
        /// Installation directory
        /// </summary>
        public string InstallationDirectory
        {
            get { return _installationDirectory; }
            set { _installationDirectory = value; }
        }

        /// <summary>
        /// Last modification date time
        /// </summary>
        [XmlIgnore]
        public DateTime LastModification;

        /// <summary>
        /// Load configuration from a file
        /// </summary>
        static public SealServerConfiguration LoadFromFile(string path, bool ignoreException)
        {
            SealServerConfiguration result = null;
            try
            {
                XmlSerializer serializer = new XmlSerializer(typeof(SealServerConfiguration));
                using (XmlReader xr = XmlReader.Create(path))
                {
                    result = (SealServerConfiguration)serializer.Deserialize(xr);
                    xr.Close();
                }

                result.InitDefaultKeyValues();
                result.InitApplicationKeys();
                result.FilePath = path;
                result.LastModification = File.GetLastWriteTime(path);
            }
            catch (Exception ex)
            {
                if (!ignoreException) throw new Exception(string.Format("Unable to read the configuration file '{0}'.\r\n{1}", path, ex.Message));
            }
            return result;
        }

        /// <summary>
        /// Save to current file
        /// </summary>
        public void SaveToFile()
        {
            SaveToFile(FilePath);
        }

        /// <summary>
        /// Save to a given file path
        /// </summary>
        public void SaveToFile(string path)
        {
            //Check last modification
            if (LastModification != DateTime.MinValue && File.Exists(path))
            {
                DateTime lastDateTime = File.GetLastWriteTime(path);
                if (LastModification != lastDateTime)
                {
                    throw new Exception("Unable to save the Server Configuration file. The file has been modified by another user.");
                }
            }

            var originalApplicationsKey = (List<KeyValue>) Helper.Clone(ApplicationKeys);
            try
            {
                foreach (var k in ApplicationKeys)
                {
                    //A key not decrypted at the load and not changed is still encrypted: kept as is (it would be encrypted twice)
                    if (_applicationKeysNotDecrypted.TryGetValue(k.Name ?? "", out var encrypted) && encrypted == k.Value) continue;
                    try
                    {
                        k.Value = EncryptValue(k.Value, ApplicationKeysKeyName);
                    }
                    catch (Exception ex)
                    {
                        Helper.WriteEventLogEntry("SealServerConfiguration", ex);
                        //The clear value is never written in the file
                        throw new Exception($"Unable to encrypt the application key '{k.Name}': {ex.Message}", ex);
                    }
                }

                var xmlOverrides = new XmlAttributeOverrides();
                XmlAttributes attrs = new XmlAttributes();
                attrs.XmlIgnore = true;
                xmlOverrides.Add(typeof(RootComponent), "Name", attrs);
                xmlOverrides.Add(typeof(RootComponent), "GUID", attrs);

                Helper.Serialize(path, this, new XmlSerializer(typeof(SealServerConfiguration), xmlOverrides));
                FilePath = path;
                LastModification = File.GetLastWriteTime(path);
            }
            finally
            {
                ApplicationKeys = originalApplicationsKey;
            }
        }


        /// <summary>
        /// True if the executable is using Windows libraries (ReportDesigner and ServerManager)
        /// </summary>
        public bool IsUsingSealLibraryWin
        {
            get
            {
                var exe = Assembly.GetExecutingAssembly().Location;
                return System.IO.Path.GetFileName(exe).ToLower() == "seallibrarywin.dll";
            }
        }

        /// <summary>
        /// Read the file content and replace the configuration keywords
        /// </summary>
        public string GetAttachedFileContent(string fileName)
        {
            return File.ReadAllText(fileName);
        }

        /// <summary>
        /// Init and decode application keys
        /// </summary>
        public void InitApplicationKeys()
        {
            _applicationKeysNotDecrypted.Clear();
            foreach (var key in ApplicationKeys)
            {
                try
                {
                    key.Value = DecryptValue(key.Value, ApplicationKeysKeyName);
                }
                catch (Exception ex)
                {
                    _applicationKeysNotDecrypted[key.Name ?? ""] = key.Value;
                    Helper.WriteEventLogEntry("SealServerConfiguration", ex);
                }
            }
        }

        readonly Dictionary<string, string> _applicationKeysNotDecrypted = new Dictionary<string, string>();

        /// <summary>
        /// Key values of the Default mode set at the installation: they are published in the source code of Seal Report
        /// </summary>
        public static readonly IReadOnlyList<(string Name, string Value)> BuiltInKeyValues = new List<(string, string)>()
        {
            (MetaConnection.PasswordKeyName, MetaConnection.PasswordKeyValue),
            (OutputEmailDevice.PasswordKeyName, OutputEmailDevice.PasswordKeyValue),
            (OutputEmailDevice.SendGridKeyName, OutputEmailDevice.SendGridKeyValue),
            (OutputEmailDevice.AzureSecretKeyName, OutputEmailDevice.AzureSecretKeyValue),
            (OutputFileServerDevice.PasswordKeyName, OutputFileServerDevice.PasswordKeyValue),
            (OutputSharePointDevice.SecretKeyName, OutputSharePointDevice.SecretKeyValue),
            (SealSecurity.AccountLinkSecretKeyName, SealSecurity.AccountLinkSecretKeyValue),
            (SealSecurity.TrustedBrowserSecretKeyName, SealSecurity.TrustedBrowserSecretKeyValue),
            (ApplicationKeysKeyName, ApplicationKeysKeyValue),
            (SchedulerPasswordKeyName, SchedulerPasswordKeyValue),
            (AIProviderConfiguration.AIProviderKeysKeyName, AIProviderConfiguration.AIProviderKeysKeyValue),
        };

        /// <summary>
        /// Init default encryption keys
        /// </summary>
        public void InitDefaultKeyValues()
        {
            lock (_keyValues)
            {
                foreach (var key in BuiltInKeyValues)
                {
                    if (!_keyValues.Exists(i => i.Name == key.Name)) _keyValues.Add(new KeyValue() { Name = key.Name, Value = key.Value });
                }
            }
        }

        /// <summary>
        /// Warning on the encryption mode, null if none: Default mode with key values published in the source code of Seal Report, or obsolete RSA key container mode
        /// </summary>
#if WINDOWS
        [DisplayName("Encryption warning"), Description("Warning on the storage and encryption mode of the secrets."), Category("Server Keys"), Id(0, 7)]
        [ReadOnly(true)]
#endif
        [XmlIgnore]
        public string EncryptionWarning
        {
            get
            {
                if (EncryptionMode == EncryptionMode.MachineRSAContainer || EncryptionMode == EncryptionMode.UserRSAContainer)
                {
                    return "This mode is obsolete: RSA keys of 1024 bits bound to one machine or one Windows account, without export, unavailable on Linux. Choose the mode 'Certificate', save the configuration and execute 'Tools > Re-encrypt Secrets'.";
                }
                if (EncryptionMode == EncryptionMode.Default)
                {
                    var published = BuiltInKeyValues.Where(i => KeyValues.Exists(j => j.Name == i.Name && j.Value == i.Value)).Select(i => i.Name).ToList();
                    if (published.Count > 0)
                    {
                        return $"The key values {(published.Count == BuiltInKeyValues.Count ? "are those" : $"'{string.Join("', '", published)}' are")} published in the source code of Seal Report: anybody having the repository files can decrypt the secrets. For a production server, choose the mode 'Certificate', save the configuration and execute 'Tools > Re-encrypt Secrets'.";
                    }
                }
                return null;
            }
        }

        /// <summary>
        /// Decrypt a value using the key name and the encryption mode
        /// </summary>
        public string DecryptValue(string value, string keyName, bool useAES = false)
        {
            if (string.IsNullOrEmpty(value)) return "";

            //A value encrypted with a certificate is decrypted with it whatever the current mode (values kept after a change of mode)
            if (CryptoHelper.IsCertificateValue(value)) return decryptCertificateValue(value, keyName);

            if (EncryptionMode == EncryptionMode.Certificate) return decryptLegacyValue(value, keyName, useAES, null);
            return decryptValueWithMode(value, keyName, useAES, EncryptionMode);
        }

        /// <summary>
        /// Decrypt a value encrypted with any mode (used to re-encrypt the secrets after a change of mode): certificate, then the current mode, then the other modes
        /// </summary>
        public string DecryptValueAnyMode(string value, string keyName, bool useAES = false)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (CryptoHelper.IsCertificateValue(value)) return decryptCertificateValue(value, keyName);
            return decryptLegacyValue(value, keyName, useAES, EncryptionMode == EncryptionMode.Certificate ? null : EncryptionMode);
        }

        string decryptCertificateValue(string value, string keyName)
        {
            var thumbprint = CryptoHelper.GetCertificateThumbprint(value);
            var certificate = FindCertificate(thumbprint);
            if (certificate == null) throw new CryptographicException($"The certificate {thumbprint} used to encrypt the value is not available: check the properties 'Certificate', 'Certificate file' and 'Previous certificates' of the server configuration.");
            return CryptoHelper.DecryptWithCertificate(value, keyName, certificate);
        }

        string decryptValueWithMode(string value, string keyName, bool useAES, EncryptionMode mode)
        {
            if (mode == EncryptionMode.MachineRSAContainer) return CryptoHelper.DecryptWithRSAContainer(value, keyName, true);
            if (mode == EncryptionMode.UserRSAContainer) return CryptoHelper.DecryptWithRSAContainer(value, keyName, false);

            var key = KeyValues.FirstOrDefault(i => i.Name == keyName);
            if (key == null) throw new CryptographicException($"No key value '{keyName}' in the server configuration.");
            return useAES ? CryptoHelper.DecryptAES(value, key.Value) : CryptoHelper.DecryptTripleDES(value, key.Value);
        }

        /// <summary>
        /// A value not encrypted with a certificate was encrypted with the key values or an RSA key container (e.g. before a change of mode and the re-encryption of the secrets).
        /// The preferred mode is tried first, then the key values of the configuration and the RSA key containers on Windows (first if the value has the size of an RSA block).
        /// </summary>
        string decryptLegacyValue(string value, string keyName, bool useAES, EncryptionMode? preferredMode)
        {
            var modes = new List<EncryptionMode>() { EncryptionMode.Default };
            if (OperatingSystem.IsWindows())
            {
                int length = 0;
                try { length = Convert.FromBase64String(value).Length; } catch { }
                var rsaFirst = length >= 128 && length % 128 == 0;
                modes.Insert(rsaFirst ? 0 : 1, EncryptionMode.MachineRSAContainer);
                modes.Insert(rsaFirst ? 1 : 2, EncryptionMode.UserRSAContainer);
            }
            if (preferredMode != null)
            {
                modes.Remove(preferredMode.Value);
                modes.Insert(0, preferredMode.Value);
            }

            Exception firstError = null;
            foreach (var mode in modes)
            {
                try
                {
                    return decryptValueWithMode(value, keyName, useAES, mode);
                }
                catch (Exception ex)
                {
                    firstError ??= ex;
                }
            }
            throw new CryptographicException($"The value is not encrypted with a certificate and cannot be decrypted with the key values or the RSA key containers: retype it or execute 'Tools > Re-encrypt secrets' with the former mode. {firstError?.Message}", firstError);
        }

        readonly Dictionary<string, X509Certificate2> _certificates = new Dictionary<string, X509Certificate2>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Certificate used to encrypt the values in Certificate mode: the certificate of the Windows store if a thumbprint is set, otherwise the certificate file
        /// </summary>
        public X509Certificate2 CurrentCertificate
        {
            get
            {
                var source = !string.IsNullOrWhiteSpace(CertificateThumbprint) ? CertificateThumbprint : CertificatePath;
                if (string.IsNullOrWhiteSpace(source)) throw new CryptographicException("Certificate mode: no certificate is defined in the server configuration (properties 'Certificate' or 'Certificate file').");
                return loadCertificate(source);
            }
        }

        /// <summary>
        /// Returns the certificate having the thumbprint among the current certificate and the previous certificates, null if not found
        /// </summary>
        public X509Certificate2 FindCertificate(string thumbprint)
        {
            var sources = new List<string>() { CertificateThumbprint, CertificatePath };
            if (!string.IsNullOrEmpty(PreviousCertificates)) sources.AddRange(PreviousCertificates.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));

            Exception firstError = null;
            foreach (var source in sources.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()))
            {
                //A thumbprint is only loaded if it is the one searched
                if (isThumbprint(source) && !normalizeThumbprint(source).Equals(thumbprint, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var certificate = loadCertificate(source);
                    if (certificate.Thumbprint.Equals(thumbprint, StringComparison.OrdinalIgnoreCase)) return certificate;
                }
                catch (Exception ex)
                {
                    firstError ??= ex;
                }
            }
            if (firstError != null) throw new CryptographicException($"The certificate {thumbprint} used to encrypt the value cannot be loaded: {firstError.Message}", firstError);
            return null;
        }

        static string normalizeThumbprint(string text)
        {
            return new string(text.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        }

        static bool isThumbprint(string source)
        {
            //A file path has a dot or a separator, a thumbprint (possibly pasted with spaces) has 40 hexadecimal digits
            return source.IndexOfAny(new[] { '.', '/', '\\' }) < 0 && normalizeThumbprint(source).Length == 40;
        }

        X509Certificate2 loadCertificate(string source)
        {
            lock (_certificates)
            {
                if (_certificates.TryGetValue(source, out var cached)) return cached;
                var certificate = isThumbprint(source) ? loadCertificateFromStores(normalizeThumbprint(source)) : loadCertificateFromFile(source, CertificatePasswordVariable);
                _certificates[source] = certificate;
                return certificate;
            }
        }

        static X509Certificate2 loadCertificateFromStores(string thumbprint)
        {
            foreach (var location in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser })
            {
                try
                {
                    using var store = new X509Store(StoreName.My, location);
                    store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                    var found = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, false);
                    if (found.Count > 0) return found[0];
                }
                catch { /* store not available (e.g. Local Machine on Linux) */ }
            }
            throw new CryptographicException($"The certificate {thumbprint} is not in the Windows stores 'Local Machine\\Personal' or 'Current User\\Personal' of this machine.");
        }

        static X509Certificate2 loadCertificateFromFile(string path, string passwordVariable)
        {
            path = FileHelper.ConvertOSFilePath(Environment.ExpandEnvironmentVariables(path.Trim()));
            if (!File.Exists(path)) throw new CryptographicException($"The certificate file '{path}' does not exist or cannot be read by the account '{Environment.UserDomainName}\\{Environment.UserName}'.");
            var extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".pfx" || extension == ".p12")
            {
                string password = string.IsNullOrEmpty(passwordVariable) ? null : Environment.GetEnvironmentVariable(passwordVariable);
                if (!string.IsNullOrEmpty(passwordVariable) && password == null) throw new CryptographicException($"The environment variable '{passwordVariable}' holding the password of the certificate file '{path}' is not defined for the account '{Environment.UserDomainName}\\{Environment.UserName}'.");
                //Ephemeral key: the private key is not written to the key stores of the machine
                return X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.EphemeralKeySet);
            }

            //PEM: private key in a .key file of the same name or in the same file, otherwise public key only (encryption only)
            var keyPath = System.IO.Path.ChangeExtension(path, ".key");
            if (File.Exists(keyPath)) return X509Certificate2.CreateFromPemFile(path, keyPath);
            var text = File.ReadAllText(path);
            if (text.Contains("PRIVATE KEY")) return X509Certificate2.CreateFromPemFile(path);
            return X509CertificateLoader.LoadCertificateFromFile(path);
        }

        /// <summary>
        /// Encrypt a value using the key name and the encryption mode
        /// </summary>
        public string EncryptValue(string value, string keyName, bool useAES = false)
        {
            if (string.IsNullOrEmpty(value)) return "";

            //Certificate mode: only the public key is required
            if (EncryptionMode == EncryptionMode.Certificate) return CryptoHelper.EncryptWithCertificate(value, keyName, CurrentCertificate);

            var key = KeyValues.FirstOrDefault(i => i.Name == keyName);
            var result = "";

            if (key != null)
            {
                if (EncryptionMode == EncryptionMode.Default)
                {
                    result = useAES ? CryptoHelper.EncryptAES(value, key.Value) : CryptoHelper.EncryptTripleDES(value, key.Value);
                }
                else if (EncryptionMode == EncryptionMode.MachineRSAContainer)
                {
                    result = CryptoHelper.EncryptWithRSAContainer(value, keyName, true);
                }
                else if (EncryptionMode == EncryptionMode.UserRSAContainer)
                {
                    result = CryptoHelper.EncryptWithRSAContainer(value, keyName, false);
                }
            }

            return result;
        }

        /// <summary>
        /// Get an application key or password
        /// </summary>
        public string GetApplicationKey(string keyName)
        {
            var key = ApplicationKeys.FirstOrDefault(i => i.Name == keyName);
            var result = "";
            if (key != null) result = key.Value;
            return result;
        }

        /// <summary>
        /// Raw value of a variable (name case-insensitive), null if the variable is not defined
        /// </summary>
        public string GetVariableRawValue(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return Variables.FirstOrDefault(i => string.Equals(i.Name?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))?.Value;
        }

        /// <summary>
        /// Retruns the build date of the assembly
        /// </summary>
        public static DateTime GetBuildDate()
        {
            var assembly = Assembly.GetAssembly(typeof(SealServerConfiguration));
            var attribute = assembly.GetCustomAttribute<BuildDateAttribute>();
            return attribute?.DateTime ?? default(DateTime);
        }

        Report _scheduleSequencerReport = null;
        /// <summary>
        /// Schedule Sequencer Report if defined
        /// </summary>
        public Report ScheduleSequencerReport
        {
            get
            {
                if (!string.IsNullOrEmpty(ScheduleSequencerPath))
                {
                    var path = System.IO.Path.Combine(Repository.ReportsFolder, ScheduleSequencerPath);
                    if (System.IO.Path.Exists(path))
                    {
                        //Reload report if necessary
                        if (_scheduleSequencerReport == null || (_scheduleSequencerReport.LastModification != File.GetLastWriteTime(path))) _scheduleSequencerReport = Report.LoadFromFile(path, Repository, false);
                    }
                }
                return _scheduleSequencerReport;
            }
        }

        /// <summary>
        /// List of schedules defined in the sequencer report
        /// </summary>
        public List<ReportSchedule> GetSequencerReportSchedules()
        {
            return (ScheduleSequencerReport != null ? ScheduleSequencerReport.Schedules : new List<ReportSchedule>());
        }

        /// <summary>
        /// Key name and values used by the application and stored at server level
        /// </summary>
        public class KeyValue
        {
            /// <summary>
            /// Display name of the key
            /// </summary>
            public override string ToString()
            {
                return Name;
            }

            /// <summary>
            /// The name of the key
            /// </summary>
#if WINDOWS
            [Category("Definition"), DisplayName("Key name"), Description("The name of the key.")]
#endif
            public string Name { get; set; }
            /// <summary>
            /// The value of the key
            /// </summary>
#if WINDOWS
            [Category("Definition"), DisplayName("Key value"), Description("The value of the key.")]
#endif
            public string Value { get; set; }
        }
    }
}

