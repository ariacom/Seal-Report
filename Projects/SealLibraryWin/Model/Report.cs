//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Web;
using System.Xml;
using System.Xml.Serialization;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Win32.TaskScheduler;
using RazorEngine.Templating;
using Seal.AI;
using Seal.Helpers;
using Seal.Renderer;
#if WINDOWS
using Seal.Forms;
using System.Drawing.Design;
using DynamicTypeDescriptor;
#endif



namespace Seal.Model
{
    /// <summary>
    /// Main Seal Report Objects: Repository (Sources, MetaData), Reports (Models, Views)   
    /// </summary>
    internal class NamespaceDoc
    {
    }

    /// <summary>
    /// Interface dedicated to log execution messages
    /// </summary>
    public interface ReportExecutionLog
    {
        /// <summary>
        /// Log a message displayed in the messages panel of the report result
        /// </summary>
        /// <param name="message"></param>
        /// <param name="args"></param>
        void LogMessage(string message, params object[] args);
    }

    /// <summary>
    /// The main Report class to store a report definition, plus extra properties for execution 
    /// </summary>
    public class Report : RootEditor, ReportExecutionLog, ICancelOperation
#if WINDOWS
, ITreeSort
#endif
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
                GetProperty("DisplayName").SetIsBrowsable(true);
                GetProperty("Guide").SetIsBrowsable(true);
                GetProperty("Kind").SetIsBrowsable(true);
                GetProperty("ViewGUID").SetIsBrowsable(!IsTaskOnly);
                GetProperty("InputValues").SetIsBrowsable(true);
                GetProperty("PrintQueries").SetIsBrowsable(true);
                GetProperty("MaxParallelModels").SetIsBrowsable(!IsTaskOnly);

                GetProperty("InitScript").SetIsBrowsable(true);
                GetProperty("NavigationScript").SetIsBrowsable(true);
                TypeDescriptor.Refresh(this);
            }
        }

        #endregion

#endif
        /// <summary>
        /// The display order in the tree view (always 0)
        /// </summary>
        public int GetSort() { return 0; }

        /// <summary>
        /// Unique identifier of the report
        /// </summary>
        public string GUID { get; set; }

        /// <summary>
        /// The report name displayed in the result. If empty, the report file name is used. The display name may contain a Razor script  if it starts with '@'.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("Display name"), Description("The report name displayed in the result. If empty, the report file name is used. The display name may contain a Razor script  if it starts with '@'."), Id(1, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Metadata)]
        public string DisplayName { get; set; } = "";
        /// <summary>
        /// True if DisplayName must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeDisplayName() { return !string.IsNullOrEmpty(DisplayName); }

        /// <summary>
        /// Name of the report after a navigation (e.g. 'Report > Value'): built from the name of the source report and from values of its result, it is displayed as is and never executed as a script
        /// </summary>
        [XmlIgnore]
        public string NavigationName = null;

        private string _displayNameEx = null;
        /// <summary>
        /// The final display name of the report. It may include script execution defined in DisplayName
        /// </summary>
        [XmlIgnore]
        public string DisplayNameEx
        {
            get
            {
                if (!string.IsNullOrEmpty(NavigationName)) return NavigationName;
                if (!string.IsNullOrEmpty(_displayNameEx)) return _displayNameEx;
                if (!string.IsNullOrEmpty(DisplayName))
                {
                    try
                    {
                        _displayNameEx = RazorHelper.CompileExecute(DisplayName, this).Trim();
                    }
                    catch (Exception ex)
                    {
                        _displayNameEx = Path.GetFileNameWithoutExtension(FilePath);
                        Helper.WriteLogException("DisplayNameEx", ex);
                    }
                }
                else
                {
                    _displayNameEx = Path.GetFileNameWithoutExtension(FilePath);
                }
                return _displayNameEx;
            }
        }

        /// <summary>
        /// Optional HTML guide displayed below the prompted restrictions when the report is executed in a browser (e.g. to explain what the report does and how to fill the input values). The text can contain HTML and, if it starts with '@', is parsed with Razor (the report being the model).
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("Guide"), Description("Optional HTML guide displayed below the prompted restrictions when the report is executed in a browser (e.g. to explain what the report does and how to fill the input values). The text can contain HTML and, if it starts with '@', is parsed with Razor (the report being the model)."), Id(2, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Metadata, Html = true)]
        public string Guide { get; set; } = "";
        /// <summary>
        /// True if Guide must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeGuide() { return !string.IsNullOrEmpty(Guide); }

        /// <summary>
        /// The guide parsed with Razor (HTML). Razor errors are caught and returned as an HTML alert so a faulty guide cannot break the report rendering.
        /// </summary>
        [XmlIgnore]
        public string GuideHtml
        {
            get
            {
                if (string.IsNullOrEmpty(Guide)) return "";
                try
                {
                    return RazorHelper.CompileExecute(Guide, this);
                }
                catch (Exception ex)
                {
                    return string.Format("<div class='alert alert-danger'>{0}</div>", Helper.ToHtml(ex.Message));
                }
            }
        }

        /// <summary>
        /// The view used by default to execute the report.
        /// </summary>
#if WINDOWS
        [DefaultValue(null)]
        [Category("Definition"), DisplayName("Current view"), Description("The view used by default to execute the report."), Id(3, 1)]
        [TypeConverter(typeof(ReportViewConverter))]
#endif
        public string ViewGUID { get; set; }

        /// <summary>
        /// GUID of the view being executed
        /// </summary>
        [XmlIgnore]
        public string CurrentViewGUID;

        /// <summary>
        /// GUID of the schedule being executed
        /// </summary>
        [XmlIgnore]
        public string CurrentScheduleGUID;

        /// <summary>
        /// Definition of additional report input values (actually a restriction used as value only that may be prompted). Input values can then be used in the task scripts or any scripts used to generate the report.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("Report Input Values"), Description("Definition of additional report input values (actually a restriction used as value only that may be prompted). Input values can then be used in the task scripts or any scripts used to generate the report."), Id(4, 1)]
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
#endif
        public List<ReportRestriction> InputValues { get; set; } = new List<ReportRestriction>();
        /// <summary>
        /// True if InputValues must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeInputValues() { return InputValues.Count > 0; }

        /// <summary>
        /// If true, the query is printed in the report messages (for debug purpose).
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("Print model queries"), Description("If true, the LINQ or SQL Query executed for the models are printed in the report messages (for debug purpose)."), Id(5, 1)]
        [DefaultValue(false)]
#endif
        public bool PrintQueries { get; set; } = false;
        /// <summary>
        /// True if PrintQueries must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializePrintQueries() { return PrintQueries; }

        /// <summary>
        /// Maximum number of SQL queries executed at the same time for the models of the same Execution set. 1 executes the models one after the other.
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("Maximum parallel models"), Description("Maximum number of SQL queries executed at the same time for the models of the same Execution set (e.g. a dashboard or a sheet with many models). 1 executes the models one after the other. A higher value shortens the reports having several slow models, but opens more connections at the same time; the Load scripts of the models still run one model after the other. Values from 1 to 16."), Id(5, 1)]
        [DefaultValue(4)]
#endif
        public int MaxParallelModels { get; set; } = 4;
        /// <summary>
        /// True if MaxParallelModels must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeMaxParallelModels() { return MaxParallelModels != 4; }

        /// <summary>
        /// Kind of report: a standard Report (models and views are executed and rendered) or a Task
        /// (a job that only executes its Tasks: ETL, data transfer, maintenance, triggering other reports; no result view is produced).
        /// </summary>
#if WINDOWS
        [Category("Definition"), DisplayName("Report kind"), Description("Report = models and views are executed and rendered. Task = only the Tasks are executed (ETL, data transfer, maintenance, triggering other reports); no result view is produced."), Id(6, 1)]
        [DefaultValue(ReportKind.Report)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public ReportKind Kind { get; set; } = ReportKind.Report;
        /// <summary>
        /// True if Kind must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeKind() { return Kind != ReportKind.Report; }

        /// <summary>
        /// True if the report is a Task (a job): only its Tasks are executed, no result view is rendered.
        /// </summary>
        [XmlIgnore]
        public bool IsTaskOnly => Kind == ReportKind.Task;

        /// <summary>
        /// List of data sources of the report (either from repository or defined in the report itself)
        /// </summary>
        public List<ReportSource> Sources { get; set; } = new List<ReportSource>();

        /// <summary>
        /// True if Sources must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSources() { return Sources.Count > 0; }

        /// <summary>
        /// List of models of the report
        /// </summary>
        public List<ReportModel> Models { get; set; } = new List<ReportModel>();

        /// <summary>
        /// True if Models must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeModels() { return Models.Count > 0; }

        /// <summary>
        /// List of outputs of the report
        /// </summary>
        public List<ReportOutput> Outputs { get; set; } = new List<ReportOutput>();
        /// <summary>
        /// True if Outputs must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeOutputs() { return Outputs.Count > 0; }

        /// <summary>
        /// List of tasks of the report
        /// </summary>
        public List<ReportTask> Tasks { get; set; } = new List<ReportTask>();
        /// <summary>
        /// True if Tasks must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeTasks()
        {
            return Tasks.Count > 0;
        }

        /// <summary>
        /// Returns an input value (Report Restriction) from a given name
        /// </summary>
        public ReportRestriction GetInputValueByName(string name)
        {
            return InputValues.FirstOrDefault(i => i.DisplayNameEl.ToLower() == name.ToLower());
        }

        /// <summary>
        /// The current list of input values restrictions of the report at execution time
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> ExecutionInputValues
        {
            get
            {
                List<ReportRestriction> result = new List<ReportRestriction>();
                foreach (ReportRestriction restriction in InputValues)
                {
                    ReportRestriction newRestriction = restriction;
                    if (ForOutput && OutputToExecute.UseCustomRestrictions)
                    {
                        newRestriction = OutputToExecute.Restrictions.FirstOrDefault(i => i.GUID == restriction.GUID);
                        if (newRestriction == null) newRestriction = restriction;
                    }
                    result.Add(newRestriction);
                }
                return result;
            }
        }

        /// <summary>
        /// List of views of the report
        /// </summary>
        public List<ReportView> Views { get; set; } = new List<ReportView>();

        /// <summary>
        /// A Razor script executed when the report is initialized for the execution. The script can be used to modify the report definition (e.g. set default values in restrictions). 
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Report Execution Init Script"), Description("A Razor script executed when the report is initialized for the execution. The script can be used to modify the report definition (e.g. set default values in restrictions)."), Id(2, 2)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string InitScript { get; set; } = "";
        /// <summary>
        /// True if InitScript must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeInitScript() { return !string.IsNullOrEmpty(InitScript); }

        /// <summary>
        /// Optional Razor Script executed if script navigation links have been added in the CellScript
        /// </summary>
#if WINDOWS
        [Category("Scripts"), DisplayName("Report Navigation Script"), Description("Optional Razor Script executed if script navigation links have been added to the report (e.g. in a dedicated task)."), Id(3, 2)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string NavigationScript { get; set; }
        /// <summary>
        /// True if NavigationScript must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeNavigationScript() { return !string.IsNullOrEmpty(NavigationScript); }


        /// <summary>
        /// Get the hyperlink string to execute the report navigation script.
        /// </summary>
        public string GetReportNavigationScriptLink(string text = "", string linkTag = "")
        {
            var guid = Guid.NewGuid().ToString();
            var link = new NavigationLink() { Type = NavigationType.ReportScript, Href = guid, Text = text, Report = this, Tag = linkTag };
            NavigationLinks.Add(guid, link);
            return link.FullHref;
        }

        /// <summary>
        /// Register a Report Script link processed by a server handler instead of the report navigation script and returns its hyperlink string (e.g. 'RS:guid').
        /// The browser posts the link with the navigation parameters to 'ActionNavigate', the handler result is returned as JSON.
        /// </summary>
        public string GetReportNavigationScriptHandlerLink(Func<NavigationLink, string> handler, string linkTag = "")
        {
            var guid = Guid.NewGuid().ToString();
            var link = new NavigationLink() { Type = NavigationType.ReportScript, Href = guid, Report = this, Tag = linkTag, ScriptHandler = handler };
            NavigationLinks.Add(guid, link);
            return link.FullHref;
        }

        /// <summary>
        /// Get the hyperlink string to execute the report navigation script to download a file.
        /// </summary>
        public string GetReportNavigationFileDownloadLink(string text = "", string linkTag = "")
        {
            var guid = Guid.NewGuid().ToString();
            var link = new NavigationLink() { Type = NavigationType.FileDownload, Href = guid, Text = text, Report = this, Tag = linkTag };
            NavigationLinks.Add(guid, link);
            return link.FullHref;
        }

        /// <summary>
        /// List of schedules of the report
        /// </summary>
        public List<ReportSchedule> Schedules { get; set; } = new List<ReportSchedule>();
        /// <summary>
        /// True if Schedules must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSchedules() { return Schedules.Count > 0; }

        /// <summary>
        /// Current repository of the report
        /// </summary>
        [XmlIgnore]
        public Repository Repository = null;

        /// <summary>
        /// Current file path of the report
        /// </summary>
        [XmlIgnore]
        public string FilePath = "";

        /// <summary>
        /// Current file path without reports directory 
        /// </summary>
        [XmlIgnore]
        public string RelativeFilePath
        {
            get
            {
                if (FilePath.StartsWith(Repository.ReportsFolder)) return FilePath.Replace(Repository.ReportsFolder, "");
                return Path.GetFileName(FilePath);
            }
        }

        /// <summary>
        /// Meta information that can be used for any purpose
        /// </summary>
        public List<StringPair> MetaInfo { get; set; } = new List<StringPair>();
        /// <summary>
        /// True if MetaInfo must be serialized
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeMetaInfo() { return MetaInfo.Count > 0 && MetaInfo.Exists(i => !string.IsNullOrEmpty(i.Value)); }

        /// <summary>
        /// Get a meta information value from its key
        /// </summary>
        public string GetMetaInfo(string key)
        { 
            return MetaInfo.FirstOrDefault(i => i.Key == key)?.Value; 
        }

        /// <summary>
        /// Set a meta information value from its key
        /// </summary>
        public void SetMetaInfo(string key, string value)
        {
            var info = MetaInfo.FirstOrDefault(i => i.Key == key);
            if (info == null)
            {
                info = new StringPair() { Key = key };
                MetaInfo.Add(info);
            }
            info.Value = value;
        }

        /// <summary>
        /// Last modification date of the report file 
        /// </summary>
        [XmlIgnore]
        public DateTime LastModification;

        /// <summary>
        /// Path of the result file after a report execution 
        /// </summary>
        [XmlIgnore]
        public string ResultFilePath;

        /// <summary>
        /// File path displayed to the user
        /// </summary>
        [XmlIgnore]
        public string DisplayResultFilePath
        {
            get
            {
                string result = ResultFilePath;
                if (ResultFilePath.StartsWith(Repository.ReportsFolder)) result = ResultFilePath.Substring(Repository.ReportsFolder.Length);
                else if (ResultFilePath.StartsWith(Repository.PersonalFolder))
                {
                    if (SecurityContext != null && ResultFilePath.StartsWith(Repository.GetPersonalFolder(SecurityContext)))
                    {
                        result = Repository.GetPersonalFolderName(SecurityContext) + ResultFilePath.Substring(Repository.GetPersonalFolder(SecurityContext).Length);
                    }
                    else result = ResultFilePath.Substring(Repository.PersonalFolder.Length);
                }
                return result;
            }
        }

        string _HTMLDisplayFilePath = "";
        /// <summary>
        /// Path of the HTML intermediate result file
        /// </summary>
        [XmlIgnore]
        public string HTMLDisplayFilePath
        {
            get
            {
                if (string.IsNullOrEmpty(_HTMLDisplayFilePath)) _HTMLDisplayFilePath = Helper.HtmlGetFilePath(FileHelper.GetUniqueFileName(Path.Combine(GenerationFolder, "result.html")));
                return _HTMLDisplayFilePath;
            }
            set { _HTMLDisplayFilePath = value; }
        }

        /// <summary>
        /// Path of the result file in HTML after a report execution (set only for PDF conversions)
        /// </summary>
        [XmlIgnore]
        public string HTMLResultFilePath;


        /// <summary>
        /// Path of the folder when executed to an output device
        /// </summary>
        [XmlIgnore]
        public string OutputFolderDeviceResultFolder
        {
            get
            {
                string result = FileHelper.TempApplicationDirectory;
                if (ForOutput)
                {
                    if (OutputToExecute.Device is OutputFolderDevice)
                    {
                        if (!string.IsNullOrEmpty(OutputToExecute.FolderPath))
                        {
                            result = Repository.ReplaceRepositoryKeyword(OutputToExecute.FolderPath);
                            if (Path.DirectorySeparatorChar == '/' && result.Contains("\\")) result = result.Replace("\\", "/");
                            else if (Path.DirectorySeparatorChar == '\\' && result.Contains("/")) result = result.Replace("/", "\\");
                            if (!Directory.Exists(result)) Directory.CreateDirectory(result);
                        }
                    }
                }
                return result;
            }
        }

        /// <summary>
        /// URL when executed from the Web Report Server 
        /// </summary>
        [XmlIgnore]
        public string WebUrl = "";

        /// <summary>
        /// If true, errors are shown in the Web Report Server
        /// </summary>
        [XmlIgnore]
        public bool ForceShowErrorMessages = false;

        /// <summary>
        /// Current identifier of the report's execution
        /// </summary>
        [XmlIgnore]
        public string ExecutionGUID = Helper.NewGUID();

        /// <summary>
        /// Current folder use for the file generation during execution
        /// </summary>
        [XmlIgnore]
        public string GenerationFolder
        {
            get
            {
                return FileHelper.TempApplicationDirectory;
            }
        }

        /// <summary>
        /// Current file name of the result file
        /// </summary>
        [XmlIgnore]
        public string ResultFileName
        {
            get
            {
                string fileName = DisplayNameEx.ToString();
                if (ForOutput)
                {
                    if (OutputToExecute.Device is OutputFolderDevice || OutputToExecute.Device is OutputFileServerDevice || OutputToExecute.Device is OutputSharePointDevice)
                    {
                        fileName = OutputToExecute.FileName.Replace(Repository.SealReportDisplayNameKeyword, FileHelper.CleanFilePath(DisplayNameEx));
                        try
                        {
                            fileName = string.Format(fileName, DateTime.Now);
                        }
                        catch(Exception ex) 
                        {
                            Helper.WriteLogException("ResultFileName", ex);
                        }
                    }
                }
                if (string.IsNullOrEmpty(fileName)) fileName = "result";
                fileName = Helper.CleanFileName(fileName);
                //Temporary result file: the display name grows with each drill or sub-report navigation ('Report > Value > Value...'), keep the path under the OS limit
                if (!ForOutput && fileName.Length > 100) fileName = fileName.Substring(0, 100).Trim();
                fileName += ".html";
                if (!ForOutput) fileName = fileName.Replace(" ", "_");
                return fileName;
            }
        }


        bool _initScriptsExecuted = false;

        /// <summary>
        /// Procedure executed before any execution: set default parameters values and executes init scripts.
        /// </summary>
        public void InitForExecution()
        {
            string fileName = "", fileFolder = "";

            //Init all execution view parameters...
            foreach (var view in Views) view.InitParameters(false);

            //Copy values from reference tasks
            foreach (var task in Tasks.OrderBy(i => i.SortOrder))
            {
                task.InitFromReferenceTask();
            }

            //Copy values from reference views
            foreach (var view in AllViews.Where(i => i.ReferenceView != null).OrderBy(i => i.SortOrder))
            {
                view.InitFromReferenceView();
            }

            //Init models
            foreach (var model in Models)
            {
                model.InitFromReferenceModel();

                model.ExecResultTableLoaded = false;
                model.ExecResultPagesBuilt = false;
            }

            if (ForOutput)
            {
                //Check custom Output Parameters 
                OutputToExecute.CopyParameters(OutputToExecute.View.Parameters);

                //Add the security context for the output if specified (not if the user of the output has been authenticated by the Security Provider for a schedule)
                if (SecurityContext?.ForSchedule != true && (!string.IsNullOrWhiteSpace(OutputToExecute.UserName) || !string.IsNullOrWhiteSpace(OutputToExecute.UserGroups)))
                {
                    SecurityContext = new SecurityUser(Repository.Security) { Name = OutputToExecute.UserName };
                    string[] groups = OutputToExecute.UserGroups.Replace(";", "\r").Replace("\r\n", "\r").Replace("\n", "\r").Split('\r');
                    foreach (string group in groups) SecurityContext.AddSecurityGroup(group);
                }

                if (!string.IsNullOrEmpty(OutputToExecute.UserCulture)) Repository.SetCultureInfo(OutputToExecute.UserCulture);
            }

            try
            {
                fileName = ResultFileName;
                fileFolder = FileHelper.TempApplicationDirectory;

                lock (Repository.PathLock)
                {
                    //get unique file name in the result folder
                    var extension = ResultExtension;
                    ResultFilePath = FileHelper.GetUniqueFileName(Path.Combine(fileFolder, fileName), "." + extension, true);
                    //Display path is always an HTML one...                    
                    HTMLDisplayFilePath = (extension == "html" && !ForOutput) ? ResultFilePath : FileHelper.GetUniqueFileName(Path.Combine(GenerationFolder, FileHelper.GetResultFilePrefix(ResultFilePath) + ".html"), "", true);
                    Debug.WriteLine(string.Format("ResultFilePath:{0} HTMLDisplayFilePath:{1} for {2}", ResultFilePath, HTMLDisplayFilePath, OutputToExecute != null ? OutputToExecute.Name : ""));
                }

                //Clear some cache values...
                _displayNameEx = null;

            }
            catch (Exception ex)
            {
                Helper.WriteLogException("InitForExecution, report path", ex);
                Cancel = true;
                if (string.IsNullOrEmpty(fileFolder) && OutputToExecute != null && !string.IsNullOrEmpty(OutputToExecute.FolderPath)) fileFolder = OutputToExecute.FolderPath;
                ExecutionErrors += string.Format("Error initializing report Path, check your report execution or output Path '{0}'\r\n{1}\r\n", Path.Combine(fileFolder, fileName), ex.Message);
                ExecutionErrorStackTrace = ex.StackTrace;
            }

            //Init scripts
            if (!_initScriptsExecuted)
            {
                //First config
                if (!string.IsNullOrEmpty(Repository.Configuration.InitScript))
                {
                    try
                    {
                        RazorHelper.CompileExecute(Repository.Configuration.InitScript, this);
                    }
                    catch (Exception ex2)
                    {
                        Helper.WriteLogException("InitForExecution,configuration init script", ex2);
                        ExecutionErrors += string.Format("Error executing configuration init script:\r\n{0}\r\n", ex2.Message);
                        ExecutionErrorStackTrace = ex2.StackTrace;
                    }
                }

                //Then source
                foreach (var source in Sources.Where(i => !string.IsNullOrEmpty(i.InitScript)))
                {
                    if (Models.Exists(i => i.SourceGUID == source.GUID))
                    {
                        try
                        {
                            RazorHelper.CompileExecute(source.InitScript, source);
                        }
                        catch (Exception ex2)
                        {
                            Helper.WriteLogException("InitForExecution,source init script", ex2);
                            ExecutionErrors += string.Format("Error executing source init script for '{0}'\r\n{1}\r\n", source.Name, ex2.Message);
                            ExecutionErrorStackTrace = ex2.StackTrace;
                        }
                    }
                }

                //Finally report
                if (!string.IsNullOrEmpty(InitScript))
                {
                    try
                    {
                        RazorHelper.CompileExecute(InitScript, this);
                    }
                    catch (Exception ex2)
                    {
                        Helper.WriteLogException("InitForExecution,report init script", ex2);
                        Cancel = true;
                        ExecutionErrors += string.Format("Error executing report init script:\r\n{0}\r\n", ex2.Message);
                        ExecutionErrorStackTrace = ex2.StackTrace;
                    }
                }
                _initScriptsExecuted = true;
                InitScriptsExecutionMessages = ExecutionMessages;
            }

            //Init enum values
            foreach (var restriction in AllRestrictions.Where(i => i.IsEnumRE))
            {
                restriction.SetEnumHtmlIds();
            }

            //First selection for enum values
            foreach (var restriction in AllRestrictions.Where(i => i.IsEnumRE && i.FirstSelection != FirstEnumSelection.None))
            {
                restriction.EnumValues.Clear();
                if (restriction.FirstSelection == FirstEnumSelection.All)
                {
                    restriction.EnumValues.AddRange(from v in restriction.MetaEnumValuesRE select v.Id);
                }
                else if (restriction.FirstSelection == FirstEnumSelection.First && restriction.MetaEnumValuesRE.Count > 0)
                {
                    restriction.EnumValues.Add(restriction.MetaEnumValuesRE.First().Id);
                }
                if (restriction.FirstSelection == FirstEnumSelection.Last && restriction.MetaEnumValuesRE.Count > 0)
                {
                    restriction.EnumValues.Add(restriction.MetaEnumValuesRE.Last().Id);
                }
                restriction.FirstSelection = FirstEnumSelection.None;
            }
        }

        /// <summary>
        /// After execution, indicates if the report has validation errors
        /// </summary>
        [XmlIgnore]
        public bool HasValidationErrors
        {
            get { return AllRestrictions.Exists(i => !string.IsNullOrEmpty(i.ValidationErrors)); }
        }

        /// <summary>
        ///Execution messages got after the init scripts executions
        /// </summary>
        [XmlIgnore]
        public string InitScriptsExecutionMessages = "";

        /// <summary>
        ///Execution messages after execution
        /// </summary>
        [XmlIgnore]
        public string ExecutionMessages;

        /// <summary>
        /// Execution messages limited for display
        /// </summary>
        public string ExecutionMessagesToDisplay
        {
            get
            {
                var maxLen = 3000000; //3 millions of characters
                return ExecutionMessages.Length > maxLen ? ExecutionMessages.Substring(ExecutionMessages.Length - maxLen, maxLen) : ExecutionMessages;
            }
        }

        /// <summary>
        ///Execution errors after execution
        /// </summary>
        [XmlIgnore]
        public string ExecutionErrors;

        /// <summary>
        ///Execution errors stack trace after execution
        /// </summary>
        [XmlIgnore]
        public string ExecutionErrorStackTrace;

        /// <summary>
        ///Optional initiator of the execution
        /// </summary>
        [XmlIgnore]
        public Report ExecutionInitiator;

        /// <summary>
        ///Execution errors after execution used by the Web Report Server
        /// </summary>
        [XmlIgnore]
        public string WebExecutionErrors
        {
            get
            {
                if (!string.IsNullOrEmpty(WebUrl) && !HasValidationErrors && !string.IsNullOrEmpty(ExecutionErrors) && !ForceShowErrorMessages)
                {
                    //a query stopped by a timeout: the user can narrow the criteria, the detail stays in the logs
                    return Translate(HasQueryTimeout ? QueryTimeoutMessage : "This report has execution errors. Please check details in the Logs Files...");
                }
                return ExecutionErrors;
            }
        }

        /// <summary>
        /// True if a query of the last execution was stopped by a timeout of the command or of the database server (see Helper.IsQueryTimeout)
        /// </summary>
        [XmlIgnore]
        public bool HasQueryTimeout = false;

        /// <summary>
        /// Message shown when a query was stopped by a timeout (text to translate)
        /// </summary>
        public const string QueryTimeoutMessage = "The query took too long and was stopped. Add criteria to narrow it, then run the report again.";

        /// <summary>
        /// HTML page written as result file when the result could not be rendered in the format of the execution (e.g. the browser converting the result
        /// in PDF did not start): a translated message. The detail of the error is shown out of the Web Report Server, or to the users allowed to see
        /// the error details (ForceShowErrorMessages); otherwise it is only in the logs and in the execution errors.
        /// </summary>
        public string GetResultErrorPage(string error)
        {
            bool showDetail = string.IsNullOrEmpty(WebUrl) || ForceShowErrorMessages;
            var title = Translate("The result could not be generated");
            var message = Translate("The result of the report '{0}' could not be generated in the format {1}.", DisplayNameEx, Helper.GetEnumDescription(typeof(ReportFormat), Format));
            var advice = Translate("Please try again later or choose another format. The error has been recorded.");
            var detail = "";
            if (showDetail && !string.IsNullOrEmpty(error))
            {
                if (Repository != null && !string.IsNullOrEmpty(Repository.RepositoryPath)) error = error.Replace(Repository.RepositoryPath, "");
                detail = $"<pre style='white-space:pre-wrap;font-size:12px;color:#555;border-top:1px solid #ddd;padding-top:12px;margin-top:24px'>{HttpUtility.HtmlEncode(error)}</pre>";
            }
            //Web Report Server: the file is served by /ViewResult, the icon of the web interface is relative to it (a PDF or plain page has no icon tag otherwise)
            var icon = string.IsNullOrEmpty(WebUrl) ? "" : "<link rel='icon' href='img/favicon.ico'>";
            return $"<!DOCTYPE html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width, initial-scale=1'>{icon}<title>{HttpUtility.HtmlEncode(title)}</title></head>" +
                $"<body style='font-family:Helvetica,Arial,sans-serif;margin:0;padding:60px 16px;color:#212529'><div style='max-width:760px;margin:0 auto'>" +
                $"<h3 style='font-weight:600'>{HttpUtility.HtmlEncode(title)}</h3><p>{HttpUtility.HtmlEncode(message)}</p><p>{HttpUtility.HtmlEncode(advice)}</p>{detail}</div></body></html>";
        }

        /// <summary>
        /// Indicates if the execution messages are shown in the report
        /// </summary>
        [XmlIgnore]
        public bool ShowExecutionMessages
        {
            get
            {
                //A Task report (a job) has no result view: always lead with the execution messages
                if (IsTaskOnly) return true;
                return ((ExecutionView.GetValue("messages_mode") == "enabledshown")
                    || (ExecutionView.GetValue("messages_mode") == "enabledshownexec" && (Status == ReportStatus.NotExecuted || Status == ReportStatus.Executing))
                    || (ExecutionView.GetValue("messages_mode") == "enabled" && !string.IsNullOrEmpty(WebExecutionErrors))
                    );
            }
        }

        /// <summary>
        /// Error messages got during the load of the report
        /// </summary>
        [XmlIgnore]
        public string LoadErrors = "";

        /// <summary>
        /// Warning messages in case of product upgrade
        /// </summary>
        [XmlIgnore]
        public string UpgradeWarnings = "";

        /// <summary>
        /// Error messages got during the parsing of the templates
        /// </summary>
        [XmlIgnore]
        public string TemplateParsingErrors;

        /// <summary>
        /// Execution status of the report
        /// </summary>
        [XmlIgnore]
        public ReportStatus Status = ReportStatus.NotExecuted;

        /// <summary>
        /// Name of the report during its execution
        /// </summary>
        [XmlIgnore]
        public string ExecutionName
        {
            get { return TranslateDisplayName((string.IsNullOrEmpty(DisplayNameEx) ? ExecutionView.Name : DisplayNameEx)) + (OutputToExecute != null && Status != ReportStatus.RenderingResult ? string.Format(" - {0}", TranslateOutputName(OutputToExecute.Name)) : ""); }
        }

        /// <summary>
        /// List of tasks to be executed (actually tasks enabled)
        /// </summary>
        [XmlIgnore]
        public List<ReportTask> ExecutionTasks
        {
            get
            {
                return Tasks.Where(i => i.Enabled).ToList();
            }
        }

        List<ReportModel> _executionModels;
        /// <summary>
        /// List of model to process during the report execution. By default, only models involved in displayed views are executed, unless they have the ForceModelsLoad flag set to true.
        /// </summary>
        [XmlIgnore]
        public List<ReportModel> ExecutionModels
        {
            get
            {
                if (_executionModels == null)
                {
                    _executionModels = new List<ReportModel>();
                    if (_executionModelsFilter != null)
                    {
                        //Only the models requested (data request of the AI agent): the views are not used to choose them
                        _executionModels = _executionModelsFilter.Where(i => i.Elements.Count > 0).ToList();
                    }
                    else if (ExecutionView.GetBoolValue(Parameter.ForceModelsLoad))
                    {
                        _executionModels = Models.Where(i => i.Elements.Count > 0).ToList();
                    }
                    else
                    {
                        GetModelsToExecute(ExecutionView, _executionModels);
                    }
                }
                return _executionModels;
            }
        }

        List<ReportModel> _executionModelsFilter = null;
        /// <summary>
        /// If set, only these models are executed, whether a view displays them or not (e.g. the AI agent asks for one model of a report having many): the other models are not loaded
        /// </summary>
        [XmlIgnore]
        public List<ReportModel> ExecutionModelsFilter
        {
            get { return _executionModelsFilter; }
            set
            {
                _executionModelsFilter = value;
                _executionModels = null;
            }
        }

        /// <summary>
        /// If true, the execution builds the models and runs the tasks but renders no view and generates no result file (data request of the AI agent, which reads the result tables only)
        /// </summary>
        [XmlIgnore]
        public bool DataOnly { get; set; } = false;

        /// <summary>
        /// List of all views to parse during the report execution.
        /// </summary>
        [XmlIgnore]
        public List<ReportView> ExecutionViews
        {
            get
            {
                List<ReportView> result = new List<ReportView>() { ExecutionView };
                fillFullViewList(ExecutionView.Views, result);
                return result;
            }
        }

        /// <summary>
        /// Execution progression in percentage
        /// </summary>
        [XmlIgnore]
        public int ExecutionProgression
        {
            get
            {
                int overall = ExecutionTasks.Count + ExecutionModels.Count;
                int progression = 0;
                foreach (var task in ExecutionTasks) progression += task.Progression;
                foreach (var model in ExecutionModels) progression += model.Progression;
                return overall == 0 ? 100 : progression / overall;
            }
        }

        /// <summary>
        /// Execution progression message
        /// </summary>
        [XmlIgnore]
        public string ExecutionProgressionMessage
        {
            get
            {
                TimeSpan duration = DateTime.Now - ExecutionStartDate;
                StringBuilder message = new StringBuilder("");
                if (duration.Hours > 0) message.AppendFormat("{0:00}:", Convert.ToInt32(duration.Hours));
                message.Append(string.Format("{0:00}:{1:00} {2}", duration.Minutes, duration.Seconds, Cancel ? Translate("Cancelling report...") : Translate("Executing report...")));
                return message.ToString();
            }
        }

        /// <summary>
        /// Execution progression percentage for the models processing
        /// </summary>
        [XmlIgnore]
        public int ExecutionProgressionModels
        {
            get
            {
                return ExecutionModels.Count == 0 ? 100 : (100 * ExecutionModels.Count(i => i.Progression >= 100)) / ExecutionModels.Count;
            }
        }

        /// <summary>
        /// Execution progression percentage message for the models processing
        /// </summary>
        [XmlIgnore]
        public string ExecutionProgressionModelsMessage
        {
            get
            {
                return string.Format("{0}/{1} {2}", ExecutionModels.Count(i => i.Progression >= 100), ExecutionModels.Count, ExecutionModels.Count > 1 ? Translate("Models loaded...") : Translate("Model loaded..."));
            }
        }

        /// <summary>
        /// Execution progression percentage for the tasks processing
        /// </summary>
        [XmlIgnore]
        public int ExecutionProgressionTasks
        {
            get
            {
                return ExecutionTasks.Count == 0 ? 100 : (100 * ExecutionTasks.Count(i => i.Progression >= 100)) / ExecutionTasks.Count;
            }
        }

        /// <summary>
        /// Execution progression percentage for the tasks processing
        /// </summary>
        [XmlIgnore]
        public string ExecutionProgressionTasksMessage
        {
            get
            {
                return string.Format("{0}/{1} {2}", ExecutionTasks.Count(i => i.Progression >= 100), ExecutionTasks.Count, ExecutionTasks.Count > 1 ? Translate("Tasks executed...") : Translate("Task executed..."));
            }
        }

        /// <summary>
        /// True if the report is being tested for execution (from the Server Manager)
        /// </summary>
        [XmlIgnore]
        public bool CheckingExecution = false;

        /// <summary>
        /// If false, the execution of the report is not audited as a report execution (e.g. a report executed by the System report '310 Reports - Check Executions', which audits its own check events)
        /// </summary>
        [XmlIgnore]
        public bool AuditExecution = true;

        /// <summary>
        /// True if the schedules have been modified
        /// </summary>
        [XmlIgnore]
        public bool SchedulesModified = false;


        /// <summary>
        /// True if the report is being executed
        /// </summary>
        [XmlIgnore]
        public bool IsExecuting
        {
            get { return (Status != ReportStatus.NotExecuted && Status != ReportStatus.Executed); }
        }

        /// <summary>
        /// True if the report has been cancelled
        /// </summary>
        [XmlIgnore]
        private bool _cancel = false;
        /// <summary>
        /// If true, the report execution is cancelled
        /// </summary>
        public bool Cancel { get => _cancel; set => _cancel = value; }

        /// <summary>
        /// True if the report has only to be rendered
        /// </summary>
        [XmlIgnore]
        public bool RenderOnly = false;

        /// <summary>
        /// Execution start date time
        /// </summary>
        [XmlIgnore]
        public DateTime ExecutionStartDate;

        /// <summary>
        /// Rendering date time
        /// </summary>
        [XmlIgnore]
        public DateTime ExecutionRenderingDate;

        /// <summary>
        /// Execution end date time
        /// </summary>
        [XmlIgnore]
        public DateTime ExecutionEndDate;

        /// <summary>
        /// Restriction View that has triggered the execution
        /// </summary>
        [XmlIgnore]
        public ReportView ExecutionTriggerView;

        /// <summary>
        /// Duration of the model execution
        /// </summary>
        [XmlIgnore]
        public TimeSpan ExecutionModelDuration
        {
            get { return (ExecutionRenderingDate - ExecutionStartDate); }
        }

        /// <summary>
        /// True is the report execution occured after an navigation (sub-report or drill)
        /// </summary>
        [XmlIgnore]
        public bool IsNavigating = false; //If false, do evaluate restrictions prompted...

        /// <summary>
        /// True if the report was opened by a navigation link (sub-report or drill), also in a new window where IsNavigating is reset. The init scripts may test it to keep the restrictions set by the navigation.
        /// </summary>
        [XmlIgnore]
        public bool FromNavigation = false;

        /// <summary>
        /// True if the report has navigation links in the result
        /// </summary>
        [XmlIgnore]
        public bool HasNavigation = false; //If true, navigation must be activated...

        //Output management
        /// <summary>
        /// Current report output to execute
        /// </summary>
        [XmlIgnore]
        public ReportOutput OutputToExecute = null;

        /// <summary>
        /// Web Report Server: identifier of the web schedule whose restriction values are being edited (the report is executed without its output and its view shows the button to save the values for the schedule)
        /// </summary>
        [XmlIgnore]
        public string WebScheduleGUID = null;

        /// <summary>
        /// True if the execution is for a report output
        /// </summary>
        [XmlIgnore]
        public bool ForOutput
        {
            get { return OutputToExecute != null; }
        }

        /// <summary>
        /// True if the execution generates only the report body (not headers)
        /// </summary>
        [XmlIgnore]
        public bool OnlyBody = false;

        /// <summary>
        /// Task set if only one task has to be executed
        /// </summary>
        [XmlIgnore]
        public ReportTask TaskToExecute = null;

        /// <summary>
        /// True if the html display result is being generated
        /// </summary>
        [XmlIgnore]
        public bool GenerateHTMLDisplay
        {
            get
            {
                return Status == ReportStatus.RenderingDisplay || Status == ReportStatus.NotExecuted;
            }
        }

        /// <summary>
        /// True if the report is not for an output and has no external viewer
        /// </summary>
        [XmlIgnore]
        public bool IsBasicHTMLWithNoOutput
        {
            get
            {
                return !ForOutput && !HasExternalViewer;
            }
        }

        /// <summary>
        /// Context of the execution:  DesignerReport, DesignerOutput, TaskScheduler, WebReport, WebOutput
        /// </summary>
        [XmlIgnore]
        public ReportExecutionContext ExecutionContext = ReportExecutionContext.DesignerReport;

        /// <summary>
        /// Current security user of the report execution
        /// </summary>
        [XmlIgnore]
        public SecurityUser SecurityContext = null;

        /// <summary>
        /// Root view being executed
        /// </summary>
        [XmlIgnore]
        public ReportView ExecutionView
        {
            get
            {
                ReportView result = Views.FirstOrDefault(i => i.GUID == CurrentViewGUID);
                if (result == null) result = Views.FirstOrDefault(i => i.GUID == ViewGUID);
                if (result == null)
                {
                    result = Views.FirstOrDefault();
                    ViewGUID = result.GUID;
                }
                return result;
            }
        }

        /// <summary>
        /// Full execution duration
        /// </summary>
        [XmlIgnore]
        public TimeSpan ExecutionFullDuration
        {
            get { return ((ExecutionEndDate < ExecutionStartDate ? DateTime.Now : ExecutionEndDate) - ExecutionStartDate); }
        }

        /// <summary>
        /// Helper Dictionary to manage restrictions in the Web Report Server
        /// </summary>
        [XmlIgnore]
        public Dictionary<string, string> PreInputRestrictions = new Dictionary<string, string>();

        /// <summary>
        /// Helper Dictionary to manage restrictions in the Web Report Server
        /// </summary>
        [XmlIgnore]
        public Dictionary<string, string> InputRestrictions = new Dictionary<string, string>();

        /// <summary>
        /// Input restriction value for a given key
        /// </summary>
        public string GetInputRestriction(string key)
        {
            if (InputRestrictions.ContainsKey(key)) return InputRestrictions[key];
            return "";
        }

        /// <summary>
        /// True if the execution has errors
        /// </summary>
        [XmlIgnore]
        public bool HasErrors
        {
            get { return !string.IsNullOrEmpty(ExecutionErrors); }
        }

        TaskFolder _taskFolder = null;
        /// <summary>
        /// Task Folder used to store the schedules of the report
        /// </summary>
        public TaskFolder TaskFolder
        {
            get
            {
                if (_taskFolder == null)
                {
                    TaskService taskService = new TaskService();
                    _taskFolder = taskService.RootFolder.SubFolders.FirstOrDefault(i => i.Name == Repository.Configuration.TaskFolderName);
                    if (_taskFolder == null) _taskFolder = taskService.RootFolder.CreateFolder(Repository.Configuration.TaskFolderName);
                }
                return _taskFolder;
            }
        }

        /// <summary>
        /// True if the report has restrictions to prompt
        /// </summary>
        [XmlIgnore]
        public bool HasRestrictions
        {
            get { return ExecutionCommonRestrictions.Count > 0; }
        }

        /// <summary>
        /// True if the report has chart
        /// </summary>
        [XmlIgnore]
        public bool HasChart
        {
            get { return HasEChartsChart || HasChartJSChart || HasPlotlyChart || HasScottPlotChart; }
        }

        /// <summary>
        /// True if the report has ECharts chart
        /// </summary>
        [XmlIgnore]
        public bool HasEChartsChart
        {
            get { return Models.Exists(i => i.HasEChartsSerie); }
        }

        /// <summary>
        /// True if the report has a Gauge view (built with ECharts)
        /// </summary>
        [XmlIgnore]
        public bool HasGauge
        {
            get { return AllViews.Exists(i => i.TemplateName == ReportViewTemplate.GaugeName); }
        }

        /// <summary>
        /// True if the report has a Map view (built with Leaflet)
        /// </summary>
        [XmlIgnore]
        public bool HasMap
        {
            get { return AllViews.Exists(i => i.TemplateName == ReportViewTemplate.MapName); }
        }

        /// <summary>
        /// True if the picture of a Map view is inserted in the Excel result (option of the Excel renderer of the Map view, true by default): it requires the HTML result and a headless browser
        /// </summary>
        [XmlIgnore]
        public bool HasMapPictureForExcel
        {
            get { return AllViews.Exists(i => i.TemplateName == ReportViewTemplate.MapName && i.ExcelRenderer.GetBoolValue(Parameter.MapPictureParameter)); }
        }

        /// <summary>
        /// True if the picture of a Gauge view is inserted in the Excel result (option of the Excel renderer of the Gauge view, true by default): it requires the HTML result and a headless browser
        /// </summary>
        [XmlIgnore]
        public bool HasGaugePictureForExcel
        {
            get { return AllViews.Exists(i => i.TemplateName == ReportViewTemplate.GaugeName && i.ExcelRenderer.GetBoolValue(Parameter.GaugePictureParameter)); }
        }

        /// <summary>
        /// True if the report has JS chart
        /// </summary>
        [XmlIgnore]
        public bool HasChartJSChart
        {
            get { return Models.Exists(i => i.HasChartJSSerie); }
        }

        /// <summary>
        /// True if the report has Plotly chart
        /// </summary>
        [XmlIgnore]
        public bool HasPlotlyChart
        {
            get { return Models.Exists(i => i.HasPlotlySerie); }
        }

        /// <summary>
        /// True if the report has ScottPlot chart
        /// </summary>
        [XmlIgnore]
        public bool HasScottPlotChart
        {
            get { return Models.Exists(i => i.HasScottPlotSerie); }
        }

        /// <summary>
        /// Encoding of the result file
        /// </summary>
        [XmlIgnore]
        public Encoding ResultFileEncoding
        {
            get
            {
                //Utf8 by default, except for CSV where the encoding is defined by the CSV renderer of the root view
                return Format == ReportFormat.csv ? ExcelHelper.GetCsvEncoding(ExecutionView.CSVRenderer.GetValue(Parameter.CSVEncodingParameter)) : Encoding.UTF8;
            }
        }

        /// <summary>
        /// Init all references of the report: Sources, Models, Views, Taks, InputValues
        /// </summary>
        public void InitReferences()
        {
            //init report references in objects
            int i = Sources.Count;
            while (--i >= 0)
            {
                Sources[i].Report = this;
                if (Sources[i].MetaData == null)
                {
                    //metadata has gone...
                    LoadErrors += string.Format("No Metadata found, removing the source '{0}' (GUID {1})\r\n", Sources[i].Name, Sources[i].MetaSourceGUID);
                    Sources.RemoveAt(i);
                    continue;
                }
                Sources[i].InitReferences(Repository);
            }

            foreach (var model in Models)
            {
                model.Report = this;
                model.InitReferences();
            }


            foreach (var view in Views)
            {
                view.Report = this;
                view.InitReferences();
            }

            foreach (var task in Tasks)
            {
                task.Report = this;
                task.InitReferences();
            }

            foreach (var restriction in InputValues)
            {
                restriction.Report = this;
            }

            i = Outputs.Count;
            while (--i >= 0)
            {
                Outputs[i].Report = this;
                if (Outputs[i].Device == null)
                {
                    LoadErrors += string.Format("No Device found, removing the output '{0}' (GUID {1}). Check the device files in the repository folder.\r\n", Outputs[i].Name, Outputs[i].OutputDeviceGUID);
                    Outputs.RemoveAt(i);
                    continue;
                }
                Outputs[i].InitReferences();
            }

            i = Schedules.Count;
            while (--i >= 0)
            {
                Schedules[i].Report = this;
                if (!Schedules[i].IsTasksSchedule && Schedules[i].Output == null)
                {
                    LoadErrors += string.Format("No Output found, removing the schedule '{0}' (GUID {1})\r\n", Schedules[i].Name, Schedules[i].OutputGUID);
                    Schedules.RemoveAt(i);
                    continue;
                }
            }
        }

        /// <summary>
        /// Lightweight scan of a report file (without a full load) to get the flags used for the web listing:
        /// isTask = the report Kind is Task, hasSchedule = the report defines at least one schedule.
        /// </summary>
        static public (bool isTask, bool hasSchedule) GetListingFlags(string path)
        {
            var info = GetListingInfo(path);
            return (info.IsTask, info.HasSchedule);
        }

        /// <summary>
        /// Lightweight read of a report file (without a full load) for the web listing: Task kind, schedules, and the views and outputs proposed by the panel 'Views and outputs'.
        /// </summary>
        static public ReportListingInfo GetListingInfo(string path)
        {
            var result = new ReportListingInfo();
            try
            {
                //Report files are small (a few KB): a single read + substring check is the cheapest way to flag Task and schedules.
                //Safe because string values are XML-escaped (no CDATA in .srex), so these tags only appear as structural elements.
                string content = File.ReadAllText(path);
                result.IsTask = content.Contains("<Kind>Task</Kind>");
                result.HasSchedule = content.Contains("<ReportSchedule>");
                //Root views and outputs (WebExec and PublicExec are true by default, so serialized only when false)
                var root = System.Xml.Linq.XDocument.Parse(content).Root;
                var mainViewGUID = (string)root.Element("ViewGUID");
                var views = root.Element("Views")?.Elements("ReportView") ?? Enumerable.Empty<System.Xml.Linq.XElement>();
                result.OtherWebViews = views.Count(i => (string)i.Element("GUID") != mainViewGUID && (string)i.Element("WebExec") != "false");
                var outputs = root.Element("Outputs")?.Elements("ReportOutput") ?? Enumerable.Empty<System.Xml.Linq.XElement>();
                result.Outputs = outputs.Select(i => (publicExec: (string)i.Element("PublicExec") != "false", userName: (string)i.Element("UserName") ?? "")).ToList();
            }
            catch { } //best effort: a non-readable file simply gets the default values
            return result;
        }

        /// <summary>
        /// Load a report from a file
        /// </summary>
        static public Report LoadFromFile(string path, Repository repository, bool refreshEnums = true, bool forEdition = false, int retries = 0)
        {
            Report result = null;
            try
            {
                path = FileHelper.ConvertOSFilePath(path);
                if (!File.Exists(path)) throw new Exception("File not found: " + path);

                XmlSerializer serializer = new XmlSerializer(typeof(Report));
                using (XmlReader xr = XmlReader.Create(path))
                {
                    result = (Report)serializer.Deserialize(xr);
                    xr.Close();
                }
                result.FilePath = path;
                result.Repository = repository;
                result.LastModification = File.GetLastWriteTime(path);

                result.LoadErrors = "";

                if (!forEdition && result.Sources.Count > 1)
                {
                    //Remove sources not involved in execution: child tasks count (e.g. the tasks of a Loop), and a source named in a task parameter (e.g. 'source_name' of 'Load Table To Database') is kept
                    var allTasks = result.AllTasks;
                    result.Sources.RemoveAll(i => !i.ForceLoad &&
                        !result.Models.Exists(j => j.SourceGUID == i.GUID || j.SourceGUID == i.MetaSourceGUID)
                        && !result.Models.Exists(j => j.LINQSubModels.Exists(k => k.SourceGUID == i.GUID || k.SourceGUID == i.MetaSourceGUID))
                        && !allTasks.Exists(j => j.SourceGUID == i.GUID || j.Parameters.Exists(p => p.Value == i.Name)));
                }

                foreach (ReportSource source in result.Sources)
                {
                    source.Report = result;
                    source.LoadRepositoryMetaSources(repository);
                }

                result.CheckLinkedTablesSources();

                if (result.Views.Count == 0)
                {
                    var view = result.AddRootView();
                    view.Name = "View";
                }
                result.InitReferences();

                //Refresh enums
                if (refreshEnums)
                {
                    //For execution, a list is loaded the first time it is used: the lists not used by the report are never loaded
                    foreach (ReportSource source in result.Sources) source.RefreshEnumsOnDbConnection(!forEdition);
                }
            }
            catch (Exception ex)
            {
                if (ex is IOException && retries < 3)
                {
                    //File is perhaps locked during a save...try again
                    Thread.Sleep(2000);
                    result = LoadFromFile(path, repository, refreshEnums, forEdition, ++retries);
                }
                else throw new Exception(string.Format("Unable to read the file '{0}'.\r\n{1}\r\n", path, ex.Message, ex.StackTrace));
            }
            return result;
        }

        /// <summary>
        /// Create an empty report
        /// </summary>
        /// <returns>the new report</returns>
        static public Report Create(Repository repository)
        {
            Report result = new Report() { GUID = Guid.NewGuid().ToString() };
            result.FilePath = repository.TranslateReport("New report") + "." + Repository.SealReportFileExtension;
            result.Repository = repository;
            foreach (MetaSource source in repository.Sources)
            {
                result.AddSource(source);
            }
            if (result.Sources.Count == 0) result.AddSource(null);
            foreach (ReportSource source in result.Sources)
            {
                source.LoadRepositoryMetaSources(repository);
                //Remove the connection added
                if (source.Connections.Count > 1) source.Connections.RemoveAll(i => i.IsEditable);
                //And master table added for NoSQL
                if (source.IsNoSQL && source.MetaData.Tables.Count > 1) source.MetaData.Tables.RemoveAll(i => i.IsEditable);
            }

            //and a model
            if (result.Models.Count == 0)
            {
                result.AddModel(false);
            }
            //Add default views
            ReportView view = result.AddModelHTMLView();
            if (view == null) throw new Exception(string.Format("Unable to find any view in your repository. Check that your repository folder '{0}' contains all the default sub-folders and files...", repository.RepositoryPath));
            result.ViewGUID = view.GUID;

            //Creation script
            if (!string.IsNullOrEmpty(repository.Configuration.ReportCreationScript))
            {
                try
                {
                    RazorHelper.CompileExecute(repository.Configuration.ReportCreationScript, result);
                }
                catch (Exception ex)
                {
                    result.ExecutionErrors = string.Format("Error executing configuration report creation script:\r\n{0}\r\n", ex.Message);
                }
            }

            return result;
        }

        /// <summary>
        /// Save the current report to its file
        /// </summary>
        public void SaveToFile()
        {
            SaveToFile(FilePath);
        }

        /// <summary>
        /// Init GUIDs and clear schedule for a report Copy
        /// </summary>
        public void InitGUIDs()
        {
            GUID = Helper.NewGUID();

            //Sources
            foreach (var source in Sources)
            {
                var oldGUID = source.GUID;
                foreach (var model in Models.Where(i=> i.SourceGUID == oldGUID)) model.SourceGUID = source.GUID;
            }

            //Models
            foreach (var model in Models)
            {
                var oldGUID = model.GUID;
                model.GUID = Helper.NewGUID();
                foreach (var child in Models.Where(i => i.ReferenceModelGUID == oldGUID)) child.ReferenceModelGUID = model.GUID;
                foreach (var child in AllViews.Where(i => i.ModelGUID == oldGUID)) child.ModelGUID = model.GUID;
            }

            //Views
            foreach (var view in AllViews)
            {
                var oldGUID = view.GUID;
                view.GUID = Helper.NewGUID();
                if (ViewGUID == oldGUID) ViewGUID = view.GUID; 
                foreach (var child in AllViews.Where(i => i.ReferenceViewGUID == oldGUID)) child.ReferenceViewGUID = view.GUID;
                foreach (var child in Outputs.Where(i => i.ViewGUID == oldGUID)) child.ViewGUID = view.GUID;
            }

            //Output 
            foreach (var output in Outputs) output.GUID = Helper.NewGUID();

            //No schedule
            Schedules.Clear();
        }


        /// <summary>
        /// Synchronize all report schedules defined in the report with the Windows Task Scheduler.
        /// </summary>
        public void SynchronizeTasks()
        {
            try
            {
                //Synchronize all schedules...
                foreach (ReportSchedule schedule in Schedules.Where(i => !i.IsWebSchedule))
                {
                    try
                    {
                        schedule.SynchronizeTask();
                    }
                    catch (Exception ex)
                    {
                        Helper.WriteLogException("SynchronizeTasks", ex);
                    }
                }

                //Clear unused tasks
                if (Repository.UseSealScheduler)
                {
                    //The web schedules of the report are stored in the personal folders of their owners
                    foreach (var schedule in SealReportScheduler.Instance.GetSchedules().Where(i => i.ReportGUID == GUID && !i.IsWebSchedule).ToList())
                    {
                        if (!Schedules.Exists(i => i.GUID == schedule.GUID))
                        {
                            SealReportScheduler.Instance.DeleteSchedule(schedule.GUID);
                        }
                    }
                }
                else
                {
                    foreach (Task task in TaskFolder.GetTasks().Where(i => !string.IsNullOrEmpty(i.Definition.RegistrationInfo.Source) && i.Definition.RegistrationInfo.Source.StartsWith(FilePath + "\n")))
                    {
                        try
                        {
                            ReportSchedule schedule = Schedules.FirstOrDefault(i => i.TaskSource == task.Definition.RegistrationInfo.Source);
                            if (schedule == null)
                            {
                                TaskFolder.DeleteTask(task.Name);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// Save report to a given file
        /// </summary>
        public void SaveToFile(string path)
        {
            //Check last modification
            if (LastModification != DateTime.MinValue && File.Exists(path))
            {
                DateTime lastDateTime = File.GetLastWriteTime(path);
                if (LastModification != lastDateTime)
                {
                    throw new Exception("Unable to save the report file. The file has been modified by another user.");
                }
            }
            try
            {
                Serialize(path);
            }
            finally
            {
                FilePath = path;
                LastModification = File.GetLastWriteTime(path);
            }
            //Clear and synchronize tasks
            if (SchedulesModified || Repository.UseSealScheduler) SynchronizeTasks();
            SchedulesModified = false;
        }

        /// <summary>
        /// Clone a report
        /// </summary>
        public Report Clone()
        {
            Report report = (Report)Helper.Clone(this);
            report.Repository = Repository;
            report.InitReferences();
            report.FilePath = FilePath;
            report.LastModification = LastModification;
            report.NavigationName = NavigationName;
            return report;
        }

        /// <summary>
        /// Returns the XML of the report as saved by <see cref="SaveToFile(string)"/> (e.g. to check it with the <see cref="ReportCodeGuard"/> before the save)
        /// </summary>
        public string GetXml()
        {
            string result = null;
            Serialize(() =>
            {
                using (var stream = new MemoryStream())
                {
                    using (var writer = new XmlTextWriter(stream, new UTF8Encoding(false)) { Formatting = System.Xml.Formatting.Indented, Indentation = 2 })
                    {
                        new XmlSerializer(typeof(Report)).Serialize(writer, this);
                    }
                    result = Encoding.UTF8.GetString(stream.ToArray());
                }
            });
            return result;
        }

        private void Serialize(string path)
        {
            Serialize(() => Helper.Serialize(path, this));
        }

        private void Serialize(System.Action serialize)
        {
            try
            {
                foreach (var model in Models)
                {
                    foreach (var table in model.LINQSubTables) table.BeforeSerialization();
                }

                foreach (var output in Outputs)
                {
                    output.BeforeSerialization();
                }

                foreach (var task in Tasks)
                {
                    task.BeforeSerialization();
                }

                foreach (var view in Views)
                {
                    view.BeforeSerialization();
                }
                //serialize only not readonly metadata
                foreach (ReportSource source in Sources)
                {
                    source.SetToTempReferences();

                    foreach (var table in source.MetaData.Tables) table.BeforeSerialization();
                }
                serialize();
            }
            finally
            {
                foreach (ReportSource source in Sources)
                {

                    foreach (var table in source.MetaData.Tables) table.AfterSerialization();

                    source.GetFromTempReferences();
                }

                foreach (var task in Tasks)
                {
                    task.AfterSerialization();
                }

                foreach (var view in Views)
                {
                    view.AfterSerialization();
                }

                foreach (var output in Outputs)
                {
                    output.AfterSerialization();
                }

                foreach (var model in Models)
                {
                    foreach (var table in model.LINQSubTables)
                    {
                        table.AfterSerialization();
                    }
                }
            }
        }

        /// <summary>
        /// Check report sources to have all sources referenced by linked tables 
        /// </summary>
        public void CheckLinkedTablesSources()
        {
            foreach (var source in Sources.Where(i => i.IsNoSQL).ToList())
            {
                //Add linked sources referenced if necessary
                foreach (var sourceGUID in (from s in source.MetaData.TableLinks select s.SourceGUID).Distinct())
                {
                    if (!Sources.Exists(j => j.GUID == sourceGUID || j.MetaSourceGUID == sourceGUID))
                    {
                        var newSource = AddSource(Repository.Sources.FirstOrDefault(i => i.GUID == sourceGUID));
                        newSource.LoadRepositoryMetaSources(Repository);
                        if (newSource.IsNoSQL) CheckLinkedTablesSources();
                    }
                }
            }
        }

        /// <summary>
        /// Add a default source to the report
        /// </summary>
        /// <param name="source"></param>
        /// <returns></returns>
        public ReportSource AddSource(MetaSource source)
        {
            ReportSource result = ReportSource.Create(Repository, (source == null));
            result.Report = this;
            if (source != null)
            {
                result.ConnectionGUID = ReportSource.DefaultRepositoryConnectionGUID;
                result.MetaSourceGUID = source.GUID;
                result.Name = source.Name + " (Repository)";
            }
            result.Name = Helper.GetUniqueName(result.Name, (from i in Sources select i.Name).ToList());
            Sources.Add(result);

            if (source != null && source.IsNoSQL) CheckLinkedTablesSources();
            return result;
        }

        /// <summary>
        /// Remove a report source from the report
        /// </summary>
        /// <param name="source"></param>
        public void RemoveSource(ReportSource source)
        {
            if (Sources.Count == 1) throw new Exception("The report must contain at least a Data Source");

            foreach (var model in Models.Where(i => i.SourceGUID == source.GUID))
            {
                if (model.Elements.Count > 0 || !string.IsNullOrEmpty(model.RestrictionText) || model.IsSQLModel) throw new Exception(string.Format("The source '{0}' is already used by a model.", source.Name));
                model.SourceGUID = Sources.First(i => i.GUID != source.GUID).GUID;
            }

            foreach (var reportSource in Sources.Where(i => i != source))
            {
                if (reportSource.MetaData.TableLinks.Exists(i => i.SourceGUID == source.GUID || i.SourceGUID == source.MetaSourceGUID)) throw new Exception(string.Format("The source '{0}' is referenced by a table link in '{1}'.", source.Name, reportSource.Name));
            }

            Sources.Remove(source);
        }

        /// <summary>
        /// Add a default model to the report (either SQL or Standard)
        /// </summary>
        public ReportModel AddModel(bool sqlModel)
        {
            if (Sources.Count == 0) throw new Exception("Unable to create a model: No source available.\r\nPlease create or add a source first.");
            ReportSource source = Sources.FirstOrDefault(i => i.IsDefault);
            if (source == null) source = Sources[0];
            if (sqlModel && !source.IsSQL)
            {
                source = Sources.FirstOrDefault(i => i.IsSQL);
                if (source == null) throw new Exception("Unable to create a SQL model: No SQL source available.\r\nPlease create or add a SQL source first.");
            }

            ReportModel result = ReportModel.Create();
            result.Name = Helper.GetUniqueName("Model", (from i in Models select i.Name).ToList());
            if (sqlModel)
            {
                result.Table = MetaTable.Create();
                result.Table.DynamicColumns = true;
            }
            result.SourceGUID = source.GUID;
            result.Report = this;
            Models.Add(result);
            return result;
        }


        bool isModelUsedInViews(List<ReportView> views, ReportModel model)
        {
            if (views.Exists(i => i.ModelGUID == model.GUID)) return true;
            foreach (var childView in views)
            {
                if (isModelUsedInViews(childView.Views, model)) return true;
            }
            return false;
        }

        /// <summary>
        /// Remove a report model from the report
        /// </summary>
        /// <param name="model"></param>
        public void RemoveModel(ReportModel model)
        {
            if (isModelUsedInViews(Views, model)) throw new Exception(string.Format("The model '{0}' is already used by a view.", model.Name));
            if (Models.Count == 1) throw new Exception("Unable to remove the model: The report must contain at least one Model.");

            Models.Remove(model);
        }

        /// <summary>
        /// Add a default output to the report
        /// </summary>
        public ReportOutput AddOutput(OutputDevice device)
        {
            ReportOutput result = ReportOutput.Create();
            result.Name = Helper.GetUniqueName(string.Format("output ({0})", device.Name), (from i in Outputs select i.Name).ToList());
            if (device is OutputFolderDevice)
            {
                result.FolderPath = string.IsNullOrEmpty(FilePath) ? Repository.SealRepositoryKeyword + string.Format("{0}Reports{0}", Path.DirectorySeparatorChar) : Path.GetDirectoryName(FilePath).Replace(Repository.RepositoryPath, Repository.SealRepositoryKeyword);
                result.FileName = Repository.SealReportDisplayNameKeyword;
            }
            else if (device is OutputFileServerDevice)
            {
                result.FolderPath = "/";
                if (!string.IsNullOrEmpty(((OutputFileServerDevice)device).Directories)) result.FolderPath = ((OutputFileServerDevice)device).DirectoriesArray[0];
                result.FileName = Repository.SealReportDisplayNameKeyword;
            }
            else if (device is OutputSharePointDevice)
            {
                result.FolderPath = "/";
                if (!string.IsNullOrEmpty(((OutputSharePointDevice)device).Directories)) result.FolderPath = ((OutputSharePointDevice)device).DirectoriesArray[0];
                result.FileName = Repository.SealReportDisplayNameKeyword;
            }

            result.Report = this;
            result.OutputDeviceGUID = device.GUID;
            result.ViewGUID = ViewGUID;
            result.InitReferences();
            Outputs.Add(result);
            return result;
        }

        /// <summary>
        /// Remove an output from the report
        /// </summary>
        public void RemoveOutput(ReportOutput output)
        {
            var schedules = Schedules.Where(i => i.OutputGUID == output.GUID).ToList();
            int j = schedules.Count;
            while (--j >= 0)
            {
                RemoveSchedule(schedules[j]);
            }
            Outputs.Remove(output);
        }

        /// <summary>
        /// Add a default task to the report
        /// </summary>
        public ReportTask AddTask()
        {
            return AddTask(null, RepositoryServer.TaskTemplates.FirstOrDefault(i => i.Name == ReportTaskTemplate.DefaultName));
        }

        /// <summary>
        /// Add a task to the report
        /// </summary>
        public ReportTask AddTask(ReportTask parent, ReportTaskTemplate template)
        {
            ReportTask result = ReportTask.Create();
            ReportSource source = Sources.FirstOrDefault(i => i.IsDefault);
            if (source == null) source = Sources[0];
            result.SourceGUID = source.GUID;
            result.Report = this;

            var tasks = parent == null ? Tasks : parent.Tasks;
            result.SortOrder = tasks.Count > 0 ? tasks.Max(i => i.SortOrder) + 1 : 1;
            result.ParentTask = parent;

            //Apply template
            template.ParseConfiguration(result);
            result.TemplateName = template.Name;
            result.Step = template.DefaultExecutionStep;
            result.Name = Helper.GetUniqueName(template.Name, (from i in tasks select i.Name).ToList());
            result.InitParameters();

            tasks.Add(result);
            return result;
        }

        /// <summary>
        /// Remove a task from the report
        /// </summary>
        public void RemoveTask(ReportTask task)
        {
            var tasks = task.ParentTask == null ? Tasks : task.ParentTask.Tasks;
            tasks.Remove(task);
        }

        /// <summary>
        /// Add a model view to the report
        /// </summary>
        /// <returns></returns>
        public ReportView AddModelHTMLView()
        {
            return AddView(ReportViewTemplate.ModelName);
        }

        /// <summary>
        /// Add a root report view to the report
        /// </summary>
        /// <returns></returns>
        public ReportView AddRootView()
        {
            ReportViewTemplate reportTemplate = RepositoryServer.GetViewTemplate(ReportViewTemplate.ReportName);
            ReportView view = null;
            if (reportTemplate != null)
            {
                view = ReportView.Create(reportTemplate);
                view.ModelGUID = "";
                view.Report = this;
                view.InitReferences();
                Views.Add(view);
            }
            return view;
        }

        /// <summary>
        /// Add a view with a template name
        /// </summary>
        public ReportView AddView(string templateName)
        {
            ReportView view = null;
            ReportViewTemplate modelTemplate = RepositoryServer.GetViewTemplate(templateName);
            if (modelTemplate != null)
            {
                view = AddRootView();
                view.SortOrder = Views.Count > 0 ? Views.Max(i => i.SortOrder) + 1 : 1;
                if (view != null)
                {
                    view.Name = Helper.GetUniqueName("View", (from i in Views select i.Name).ToList());
                    AddChildView(view, modelTemplate);
                }
            }
            return view;
        }

        /// <summary>
        /// From a parent view, add a child view with a template name
        /// </summary>
        public ReportView AddChildView(ReportView parent, string templateName)
        {
            return AddChildView(parent, RepositoryServer.GetViewTemplate(templateName));
        }

        /// <summary>
        /// From a parent view, add a child view with a template
        /// </summary>
        public ReportView AddChildView(ReportView parent, ReportViewTemplate template)
        {
            if (Models.Count == 0) throw new Exception("Unable to create a view: No model available.\r\nPlease create a model first.");

            ReportView result = ReportView.Create(template);
            result.Name = Helper.GetUniqueName(template.Name, (from i in parent.Views select i.Name).ToList());
            result.Report = this;
            result.InitReferences();
            result.ParentView = parent;
            result.SortOrder = parent.Views.Count > 0 ? parent.Views.Max(i => i.SortOrder) + 1 : 1;
            if (template.ForReportModel)
            {
                //take a model not used in views
                result.ModelGUID = Models[0].GUID;
                foreach (var model in Models)
                {
                    if (!isModelUsedInViews(Views, model))
                    {
                        result.ModelGUID = model.GUID;
                        break;
                    }
                }
                result.Name = result.Model.Name;
            }
            parent.Views.Add(result);
            if (result.TemplateName == ReportViewTemplate.ModelName) result.AddDefaultModelViews();
            return result;
        }

        /// <summary>
        /// Remove a view from its parent 
        /// </summary>
        public void RemoveView(ReportView parent, ReportView view)
        {
            foreach (var refView in AllViews.Where(i => !string.IsNullOrEmpty(i.ReferenceViewGUID)))
            {
                var v1 = FindView(view.Views, refView.GUID);
                if (v1 == null)
                {
                    //This view has a reference and is not part of the children of the deleted view
                    var v2 = FindView(view.Views, refView.ReferenceViewGUID);
                    if (v2 != null)
                    {
                        throw new Exception(string.Format("Unable to remove the view '{0}':\r\nThis view or one of its children named '{2}' is referenced by the view '{1}'.", view.Name, refView.Name, v2.Name));
                    }
                }
            }

            foreach (var refView in AllViews)
            {
                if (refView.GetValue("widget_exec_view") == view.GUID.ToString() || refView.GetValue("restrictions_exec_view") == view.GUID.ToString() || refView.GetValue(Parameter.NavigationView) == view.GUID.ToString())
                {
                    throw new Exception(string.Format("Unable to remove the view '{0}':\r\nThis view is referenced by the view '{1}'.", view.Name, refView.Name));
                }
            }

            if (parent == null)
            {
                //Delete a root view
                foreach (ReportOutput output in Outputs)
                {
                    if (output.ViewGUID == view.GUID) throw new Exception(string.Format("Unable to remove the view '{0}':\r\nThis view is used by the output '{1}'.", view.Name, output.Name));
                }

                if (Views.Count == 1) throw new Exception("Unable to remove the view:\r\nThe report must contain at least one View.");
                Views.Remove(view);
                //Change the default view if necessary
                if (view.GUID == ViewGUID) ViewGUID = Views[0].GUID;
            }
            else
            {
                parent.Views.Remove(view);
            }
        }

        /// <summary>
        /// Add a schedule to the report
        /// </summary>
        public ReportSchedule AddSchedule(ReportOutput output)
        {
            ReportSchedule result = ReportSchedule.Create();
            string name = output != null ? string.Format("Schedule ({0})", output.Name) : "schedule for Tasks";
            result.Name = Helper.GetUniqueName(name, (from i in Schedules select i.Name).ToList());
            result.Report = this;
            if (output != null) result.OutputGUID = output.GUID;
            Schedules.Add(result);
            SchedulesModified = true;
            return result;
        }

        /// <summary>
        /// Remove a schedule from the report
        /// </summary>
        public void RemoveSchedule(ReportSchedule schedule)
        {
            Schedules.Remove(schedule);
            SchedulesModified = true;
            //Do not sync tasks here, it will be done when report is really saved...
        }

        /// <summary>
        /// The image file name of the HTML result according to execution context 
        /// </summary>
        /// <param name="fileName"></param>
        /// <returns></returns>
        public string GetImageFile(string fileName)
        {
            if (ExecutionContext == ReportExecutionContext.WebReport || ExecutionContext == ReportExecutionContext.WebOutput)
            {
                return string.Format("{0}img/{1}", WebUrl, fileName);
            }
            return Helper.HtmlGetFilePath(Path.Combine(Repository.ViewImagesFolder, fileName));
        }

        /// <summary>
        /// The image file name or source of the HTML result according to execution context 
        /// </summary>
        public string AttachImageFile(string fileName)
        {
            if (GenerateHTMLDisplay)
            {
                if (ExecutionContext == ReportExecutionContext.WebReport)
                {
                    return string.Format("{0}img/{1}", WebUrl, fileName);
                }
                //Rendering the display, we return full path with file:///
                return GetImageFile(fileName);
            }

            //generating result file (also from the Web Report Server): embed the image so the result is self-contained
            var sourceFilePath = Path.Combine(Repository.ViewImagesFolder, fileName);
            if (!File.Exists(sourceFilePath)) return GetImageFile(fileName);
            return Helper.HtmlMakeImageSrcData(sourceFilePath);
        }

        /// <summary>
        /// For Script Files, insert the attached file names or their contents according to execution context 
        /// </summary>
        public string AttachScriptFiles(string fileNames)
        {
            string result = "";
            foreach (var fileName in Helper.GetStringList(fileNames))
            {
                if (!string.IsNullOrEmpty(fileName)) result += AttachScriptFile(fileName) + "\r\n";
            }
            return result;
        }

        /// <summary>
        /// Cache-busting token appended to web asset references (?v=...): changes whenever the file changes,
        /// so browsers do not keep serving a stale cached script/css after an upgrade.
        /// </summary>
        static string GetAssetVersion(string sourceFilePath)
        {
            try { return File.GetLastWriteTimeUtc(sourceFilePath).Ticks.ToString("x"); }
            catch { return Repository.ProductVersion; }
        }

        /// <summary>
        /// For a Script File, insert the attached script file name or it content according to execution context
        /// </summary>
        public string AttachScriptFile(string fileName, string cdnPath = "")
        {
            fileName = FileHelper.ConvertOSFilePath(fileName);
            string sourceFilePath = Path.Combine(Repository.ViewScriptsFolder, fileName);
            if (!File.Exists(sourceFilePath)) return "";

            if (!string.IsNullOrEmpty(cdnPath) && !Repository.Configuration.IsLocal) return string.Format("<script type='text/javascript' src='{0}'></script>", cdnPath);

            if (GenerateHTMLDisplay)
            {
                if (ExecutionContext == ReportExecutionContext.WebReport || ExecutionContext == ReportExecutionContext.WebOutput)
                {
                    return string.Format("<script type='text/javascript' src='{0}js/{1}?v={2}'></script>", WebUrl, fileName, GetAssetVersion(sourceFilePath));
                }
                else
                {
                    //reference local file
                    string fileReference = Helper.HtmlGetFilePath(Path.Combine(Repository.ViewScriptsFolder, fileName));
                    return string.Format("<script type='text/javascript' src='{0}'></script>", fileReference);
                }
            }

            //generating result file, set the script directly in the result
            string result = "<script type='text/javascript'>\r\n";
            result += Helper.EscapeInlineScript(Repository.Configuration.GetAttachedFileContent(sourceFilePath));
            result += "\r\n</script>\r\n";
            return result;
        }

        /// <summary>
        /// Insert a set of client assets (CSS or Script) defined in a central manifest (see ClientAssets),
        /// honoring the same CDN / file reference / inlined-content modes as AttachCSSFile and AttachScriptFile.
        /// Each asset is referenced by a path relative to the web root / Views folder (e.g. "lib/bootstrap/...").
        /// </summary>
        public string AttachAssets(IEnumerable<ClientAsset> assets)
        {
            string result = "";
            if (assets == null) return result;
            foreach (var asset in assets)
            {
                if (asset == null || string.IsNullOrEmpty(asset.Path)) continue;
                result += (asset.Type == ClientAssetType.CSS ? AttachCSSPath(asset.Path, asset.Cdn) : AttachScriptPath(asset.Path, asset.Cdn)) + "\r\n";
            }
            return result;
        }

        /// <summary>
        /// Insert a Script file referenced by a path relative to the Views folder / web root
        /// (e.g. "lib/bootstrap/js/bootstrap.bundle.min.js"), according to the execution context.
        /// </summary>
        public string AttachScriptPath(string relativePath, string cdnPath = "")
        {
            relativePath = relativePath.Replace('\\', '/');
            string sourceFilePath = Path.Combine(Repository.ViewsFolder, FileHelper.ConvertOSFilePath(relativePath));
            if (!File.Exists(sourceFilePath)) return "";

            if (!string.IsNullOrEmpty(cdnPath) && !Repository.Configuration.IsLocal) return string.Format("<script type='text/javascript' src='{0}'></script>", cdnPath);

            if (GenerateHTMLDisplay)
            {
                if (ExecutionContext == ReportExecutionContext.WebReport || ExecutionContext == ReportExecutionContext.WebOutput)
                {
                    return string.Format("<script type='text/javascript' src='{0}{1}?v={2}'></script>", WebUrl, relativePath, GetAssetVersion(sourceFilePath));
                }
                //reference local file
                string fileReference = Helper.HtmlGetFilePath(sourceFilePath);
                return string.Format("<script type='text/javascript' src='{0}'></script>", fileReference);
            }

            //generating result file, set the script directly in the result
            string result = "<script type='text/javascript'>\r\n";
            result += Helper.EscapeInlineScript(Repository.Configuration.GetAttachedFileContent(sourceFilePath));
            result += "\r\n</script>\r\n";
            return result;
        }

        /// <summary>
        /// Insert a CSS file referenced by a path relative to the Views folder / web root
        /// (e.g. "lib/bootstrap/css/bootstrap.min.css"), according to the execution context.
        /// </summary>
        public string AttachCSSPath(string relativePath, string cdnPath = "")
        {
            relativePath = relativePath.Replace('\\', '/');
            string sourceFilePath = Path.Combine(Repository.ViewsFolder, FileHelper.ConvertOSFilePath(relativePath));
            if (!File.Exists(sourceFilePath)) return "";

            if (!string.IsNullOrEmpty(cdnPath) && !Repository.Configuration.IsLocal) return string.Format("<link type='text/css' href='{0}' rel='stylesheet'/>", cdnPath);

            if (GenerateHTMLDisplay)
            {
                if (ExecutionContext == ReportExecutionContext.WebReport || ExecutionContext == ReportExecutionContext.WebOutput)
                {
                    return string.Format("<link type='text/css' href='{0}{1}?v={2}' rel='stylesheet'/>", WebUrl, relativePath, GetAssetVersion(sourceFilePath));
                }
                //reference local file
                string fileReference = Helper.HtmlGetFilePath(sourceFilePath);
                return string.Format("<link type='text/css' href='{0}' rel='stylesheet'/>", fileReference);
            }

            //generating result file, set the CSS directly in the result with its local resources (fonts, images) embedded as data URIs
            string result = "<style type='text/css'>\r\n";
            result += Helper.InlineCssUrls(Repository.Configuration.GetAttachedFileContent(sourceFilePath), Path.GetDirectoryName(sourceFilePath));
            result += "\r\n</style>\r\n";
            return result;
        }

        /// <summary>
        /// For CSS Files, insert the attached file names or their contents according to execution context
        /// </summary>
        public string AttachCSSFiles(string fileNames)
        {
            string result = "";
            foreach (var fileName in Helper.GetStringList(fileNames))
            {
                if (!string.IsNullOrEmpty(fileName)) result += AttachCSSFile(fileName) + "\r\n";
            }
            return result;
        }

        /// <summary>
        /// For a CSS File, insert the attached file name or its content according to execution context 
        /// </summary>
        public string AttachCSSFile(string fileName, string cdnPath = "")
        {
            fileName = FileHelper.ConvertOSFilePath(fileName);
            string sourceFilePath = Path.Combine(Repository.ViewContentFolder, fileName);
            if (!File.Exists(sourceFilePath)) return "";

            if (!string.IsNullOrEmpty(cdnPath) && !Repository.Configuration.IsLocal) return string.Format("<link type='text/css' href='{0}' rel='stylesheet'/>", cdnPath);

            if (GenerateHTMLDisplay)
            {
                if (ExecutionContext == ReportExecutionContext.WebReport || ExecutionContext == ReportExecutionContext.WebOutput)
                {
                    return string.Format("<link type='text/css' href='{0}css/{1}?v={2}' rel='stylesheet'/>", WebUrl, fileName, GetAssetVersion(sourceFilePath));
                }
                else
                {
                    //reference local file
                    string fileReference = Helper.HtmlGetFilePath(Path.Combine(Repository.ViewContentFolder, fileName));
                    return string.Format("<link type='text/css' href='{0}' rel='stylesheet'/>", fileReference);
                }
            }

            //generating result file, set the CSS directly in the result with its local resources (fonts, images) embedded as data URIs
            string result = "<style type='text/css'>\r\n";
            result += Helper.InlineCssUrls(Repository.Configuration.GetAttachedFileContent(sourceFilePath), Path.GetDirectoryName(sourceFilePath));
            result += "\r\n</style>\r\n";
            return result;
        }


        private List<ReportRestriction> _executionCommonRestrictions = null;
        /// <summary>
        /// List of common restrictions prompted at execution
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> ExecutionCommonRestrictions
        {
            get
            {
                if (_executionCommonRestrictions == null)
                {
                    _executionCommonRestrictions = new List<ReportRestriction>();
                    var allRestrictions = AllExecutionRestrictions.Where(i => i.Prompt != PromptType.None || i.AllowAPI).OrderBy(i => i.DisplayOrder);
                    foreach (ReportRestriction restriction in allRestrictions)
                    {
                        if (restriction.IsInputValue || !_executionCommonRestrictions.Exists(i => i.IsIdenticalForPrompt(restriction)))
                        {
                            //Check that the restriction (or one identical) is not displayed in a restriction view
                            bool inRestrictionView = false;
                            foreach (var view in AllViews.Where(i => i.Template.IsRestrictionsView))
                            {
                                foreach (var restr2 in allRestrictions.Where(i => i.IsIdenticalForPrompt(restriction)))
                                {
                                    if (view.RestrictionsGUID.Contains(restr2.GUID)) inRestrictionView = true;
                                }
                            }
                            if (inRestrictionView) continue;

                            //Ok, add it
                            _executionCommonRestrictions.Add(restriction);
                        }
                    }

                    //Set same index in all models
                    foreach (ReportModel model in ExecutionModels)
                    {
                        foreach (ReportRestriction restriction in _executionCommonRestrictions)
                        {
                            ReportRestriction modelRestriction = model.Restrictions.Union(model.AggregateRestrictions).Union(model.CommonRestrictions).FirstOrDefault(i => i != restriction && i.IsIdenticalForPrompt(restriction));
                            if (modelRestriction != null) modelRestriction.HtmlIndex = restriction.HtmlIndex;

                            if (model.IsLINQ)
                            {
                                //Apply also for sub-models
                                foreach (ReportModel subModel in model.LINQSubModels)
                                {
                                    ReportRestriction subModelRestriction = subModel.Restrictions.Union(subModel.AggregateRestrictions).Union(subModel.CommonRestrictions).FirstOrDefault(i => i != restriction && i.IsIdenticalForPrompt(restriction));
                                    if (subModelRestriction != null) subModelRestriction.HtmlIndex = restriction.HtmlIndex;
                                }
                            }
                        }
                    }
                }
                return _executionCommonRestrictions;
            }
            set
            {
                _executionCommonRestrictions = value;
            }
        }

        /// <summary>
        /// List of restrictions prompted at execution from the Report Result
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> ExecutionPromptedRestrictions
        {
            get
            {
                return ExecutionCommonRestrictions.Where(i => i.Prompt != PromptType.None).OrderBy(i => i.DisplayOrder).ToList();
            }
        }

        /// <summary>
        /// Returns true if the restriction is referenced by a Restriction View
        /// </summary>
        /// <param name="restriction"></param>
        /// <returns></returns>
        public bool IsInRestrictionView(ReportRestriction restriction)
        {
            foreach (var view in AllViews.Where(i => i.Template.IsRestrictionsView))
            {
                if (view.Restrictions.Contains(restriction)) return true;
            }
            return false;
        }

        private List<ReportRestriction> _executionViewRestrictions = null;
        /// <summary>
        /// List of all view restrictions prompted at execution
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> ExecutionViewRestrictions
        {
            get
            {
                if (_executionViewRestrictions == null)
                {
                    _executionViewRestrictions = new List<ReportRestriction>();

                    foreach (var view in AllViews.Where(i => i.Template.IsRestrictionsView))
                    {
                        foreach (ReportRestriction restriction in view.Restrictions)
                        {
                            if ((restriction.IsInputValue && !_executionViewRestrictions.Exists(i => i == restriction)) || !_executionViewRestrictions.Exists(i => i.IsIdenticalForPrompt(restriction)))
                            {
                                //Force prompt if the restriction is involved in a view
                                if (restriction.Prompt == PromptType.None) restriction.Prompt = PromptType.Prompt;
                                restriction.IsViewRestriction = true;
                                _executionViewRestrictions.Add(restriction);
                            }
                        }
                    }

                    //Copy similar restriction in all models
                    foreach (ReportModel model in ExecutionModels)
                    {
                        foreach (ReportRestriction restriction in _executionViewRestrictions)
                        {
                            ReportRestriction modelRestriction = model.Restrictions.Union(model.AggregateRestrictions).Union(model.CommonRestrictions).FirstOrDefault(i => i != restriction && i.IsIdenticalForPrompt(restriction));
                            if (modelRestriction != null && !modelRestriction.IsForNavigation)
                            {
                                modelRestriction.CopyForPrompt(restriction);
                            }
                        }

                        if (model.IsLINQ)
                        {
                            foreach (ReportModel subModel in model.LINQSubModels)
                            {
                                foreach (ReportRestriction restriction in _executionViewRestrictions)
                                {
                                    ReportRestriction modelRestriction = subModel.Restrictions.Union(subModel.AggregateRestrictions).Union(subModel.CommonRestrictions).FirstOrDefault(i => i != restriction && i.IsIdenticalForPrompt(restriction));
                                    if (modelRestriction != null && !modelRestriction.IsForNavigation)
                                    {
                                        modelRestriction.CopyForPrompt(restriction);
                                    }
                                }

                            }
                        }
                    }
                }
                return _executionViewRestrictions;
            }
            set
            {
                _executionViewRestrictions = value;
            }
        }

        /// <summary>
        /// List of all elements of all models of the report
        /// </summary>
        [XmlIgnore]
        public List<ReportElement> AllElements
        {
            get
            {
                var result = new List<ReportElement>();
                foreach (ReportModel model in Models)
                {
                    result.AddRange(model.Elements);
                    foreach (var subModel in model.LINQSubModels)
                    {
                        result.AddRange(subModel.Elements);
                    }
                }
                return result;
            }
        }


        /// <summary>
        /// List of all restrictions of all models of the report, plus the input values
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> AllRestrictions
        {
            get
            {
                var result = new List<ReportRestriction>();
                result.AddRange(InputValues);
                foreach (ReportModel model in Models)
                {
                    result.AddRange(model.Restrictions.Union(model.AggregateRestrictions).Union(model.CommonRestrictions));
                    foreach (var subModel in model.LINQSubModels)
                    {
                        result.AddRange(subModel.Restrictions.Union(subModel.AggregateRestrictions).Union(subModel.CommonRestrictions));
                    }
                }
                return result;
            }
        }

        /// <summary>
        /// List of all restrictions involved in the execution
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> AllExecutionRestrictions
        {
            get
            {
                List<ReportRestriction> result = new List<ReportRestriction>();
                result.AddRange(ExecutionInputValues);
                foreach (ReportModel model in ExecutionModels)
                {
                    result.AddRange(model.ExecutionRestrictions.Union(model.ExecutionAggregateRestrictions).Union(model.ExecutionCommonRestrictions));
                    if (model.IsLINQ)
                    {
                        foreach (var subModel in model.LINQSubModels) result.AddRange(subModel.ExecutionRestrictions.Union(subModel.ExecutionAggregateRestrictions).Union(subModel.ExecutionCommonRestrictions));
                    }
                }
                return result;
            }
        }

        /// <summary>
        /// For a given view, fill the list of models to execute
        /// </summary>
        public void GetModelsToExecute(ReportView view, List<ReportModel> result)
        {
            if (view.Model != null && view.Model.Elements.Count > 0 && !result.Contains(view.Model))
            {
                result.Add(view.Model);
            }
            foreach (var child in view.Views) GetModelsToExecute(child, result);
        }

        /// <summary>
        /// Current view used when parsing
        /// </summary>
        [XmlIgnore]
        public ReportView CurrentView;

        /// <summary>
        /// Current model view used when parsing
        /// </summary>
        [XmlIgnore]
        public ReportView CurrentModelView;

        /// <summary>
        /// Current page used when parsing
        /// </summary>
        [XmlIgnore]
        public ResultPage CurrentPage;

        /// <summary>
        /// Current Excel objects used by the ExcelRenderer
        /// </summary>
        [XmlIgnore]
        public ExcelResult ExcelResult;

        /// <summary>
        /// Current PDF objects used by the PDFRenderer
        /// </summary>
        [XmlIgnore]
        public PDFResult PDFResult;

        /// <summary>
        /// Current Json objects used by the JsonRenderer
        /// </summary>
        [XmlIgnore]
        public JsonResult JsonResult;

        /// <summary>
        /// Translate a reference text from the Report context
        /// </summary>
        public string Translate(string reference)
        {
            if (ExecutionView == null) return reference;
            return Repository.Translate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "Report", reference);
        }

        /// <summary>
        /// Translate in a JavaScript format a reference text from the Report context 
        /// </summary>
        public string TranslateToJS(string reference)
        {
            return Helper.ToJS(Translate(reference));
        }

        /// <summary>
        /// Translate a reference text from a given context
        /// </summary>
        public string ContextTranslate(string context, string reference)
        {
            if (ExecutionView == null) return reference;
            return Repository.Translate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, context, reference);
        }

        /// <summary>
        /// Translate a reference text from the Report context with args parameter
        /// </summary>
        public string Translate(string reference, params object[] args)
        {
            try
            {
                return string.Format(Translate(reference), args);
            }
            catch
            {
                return reference;
            };
        }

        /// <summary>
        /// Translate a date keyword
        /// </summary>
        public string TranslateDateKeywords(string value)
        {
            string result = value;
            foreach (string name in Enum.GetNames(typeof(DateRestrictionKeyword)))
            {
                result = result.Replace(name, Translate(name));
            }
            return result;
        }

        /// <summary>
        /// Translate a date keyword in english
        /// </summary>
        public string TranslateDateKeywordsToEnglish(string value)
        {
            string result = value;
            foreach (string name in Enum.GetNames(typeof(DateRestrictionKeyword)))
            {
                result = result.Replace(Translate(name), name);
            }
            return result;
        }

        /// <summary>
        /// List of date keywords in english
        /// </summary>
        [XmlIgnore]
        public string DateKeywordsList
        {
            get
            {
                string result = "";
                foreach (string name in Enum.GetNames(typeof(DateRestrictionKeyword)))
                {
                    Helper.AddValue(ref result, ",", Translate(name));
                }
                return result;
            }
        }

        /// <summary>
        /// Current culture of the execution
        /// </summary>
        [XmlIgnore]
        public CultureInfo CultureInfo
        {
            get { return ExecutionView.CultureInfo; }
        }

        /// <summary>
        /// True if the report result has an external viewer (different from HTML)
        /// </summary>
        [XmlIgnore]
        public bool HasExternalViewer
        {
            get
            {
                return Format != ReportFormat.html && Format != ReportFormat.print;
            }
        }

        /// <summary>
        /// True if the server pagination for DataTables is enabled
        /// </summary>
        [XmlIgnore]
        public bool IsServerPaginationEnabled
        {
            get
            {
                return ExecutionView.GetBoolValue(Parameter.ServerPaginationParameter) && !PrintLayout && Format != ReportFormat.csv && !ForOutput;
            }
        }

        /// <summary>
        /// Report format
        /// </summary>
        [XmlIgnore]
        public ReportFormat Format
        {
            get { 
                var format = ExecutionView.GetValue(Parameter.ReportFormatParameter);
                //from 8.2: converter not supported anymore -> formats to new formats
                if (format == "excel") format = "Excel";
                else if (format == "pdf") format = "PDF";

                ReportFormat result;
                if (Enum.TryParse(format, out result)) return result;

                return ReportFormat.html;
            }
            set { ExecutionView.SetParameter(Parameter.ReportFormatParameter, value.ToString()); }
        }

        /// <summary>
        /// Current renderer (if any) used for the execution
        /// </summary>
        public RootRenderer Renderer 
        {
            get { return ExecutionView.Renderer; }
        }


        /// <summary>
        /// File extension of the result file
        /// </summary>
        [XmlIgnore]
        public string ResultExtension
        {
            get
            {

                return (Renderer?.GetFileExtension())??"html";
            }
        }

        /// <summary>
        /// True if the print layout should be used for the HTML generation 
        /// </summary>
        [XmlIgnore]
        public bool PrintLayout
        {
            get {
                if ((Status == ReportStatus.RenderingDisplay || Status == ReportStatus.NotExecuted) && ForOutput) return false;
                return (Format == ReportFormat.print); 
            }
        }

        /// <summary>
        /// List of drill parents at execution
        /// </summary>
        [XmlIgnore]
        public List<string> DrillParents = new List<string>();


        /// <summary>
        /// List of links used for Script navigation
        /// </summary>
        [XmlIgnore]
        public Dictionary<string, NavigationLink> NavigationLinks = new Dictionary<string, NavigationLink>();

        /// <summary>
        /// Navigations (sub-report, drill or report execution links) issued in the result of the report: only these navigations can be executed from the report
        /// </summary>
        [XmlIgnore]
        public HashSet<string> AllowedNavigations = new HashSet<string>();

        /// <summary>
        /// Register a navigation built by a script (e.g. 'rpa=...' for a sub-report or 'RE:...' for a report execution) so it can be executed from the result of the report, and returns it.
        /// The navigations of the cell links are registered automatically when the links are rendered.
        /// </summary>
        public string RegisterNavigation(string navigation)
        {
            lock (AllowedNavigations)
            {
                AllowedNavigations.Add(navigation);
            }
            return navigation;
        }

        /// <summary>
        /// True if the navigation has been issued in the result of the report
        /// </summary>
        public bool IsNavigationAllowed(string navigation)
        {
            lock (AllowedNavigations)
            {
                return AllowedNavigations.Contains(navigation);
            }
        }

        Dictionary<string, bool> _navigationReportRights = new Dictionary<string, bool>();
        /// <summary>
        /// True if the security context can execute the report of a sub-report or report execution link (always true without security context). The result is cached per report path.
        /// </summary>
        public bool CanExecuteNavigationLink(NavigationLink link)
        {
            if (SecurityContext == null) return true;
            string path;
            if (link.Type == NavigationType.SubReport) path = NavigationContext.GetSubReportPath(HttpUtility.ParseQueryString(link.Href).Get("rpa"), Repository);
            else if (link.Type == NavigationType.ReportExecution) path = NavigationContext.GetReportExecutionPath(link.Href, Repository);
            else return true;
            if (string.IsNullOrEmpty(path)) return true; //No path (e.g. navigation to a previous execution)

            lock (_navigationReportRights)
            {
                if (!_navigationReportRights.TryGetValue(path, out bool result))
                {
                    try
                    {
                        result = SecurityContext.CanExecuteNavigationReport(path);
                    }
                    catch
                    {
                        result = false;
                    }
                    _navigationReportRights[path] = result;
                }
                return result;
            }
        }


        /// <summary>
        /// Names of the view parameters changed by the result page when a report is viewed (buttons, menus and tabs selected), in addition to the parameters of the result options panel.
        /// A custom view template calling processSubmitViewParameter() for another parameter must add its name here (e.g. in the Init Script of the server configuration): never a parameter rendered as code.
        /// </summary>
        public static readonly HashSet<string> UserViewParameters = new HashSet<string>() { "show_guide", "restriction_button", "information_mode", "messages_mode", Parameter.AutoScrollParameter, "model_menu_index", "tab_selected_index" };

        /// <summary>
        /// True if a user viewing the report can set the parameter to the value: the value must have the type of the parameter and a text cannot contain active HTML content
        /// </summary>
        static bool isUserParameterValue(Parameter parameter, string value)
        {
            if (string.IsNullOrEmpty(value)) return true;
            switch (parameter.Type)
            {
                case ViewParameterType.Boolean:
                    return bool.TryParse(value, out _);
                case ViewParameterType.Numeric:
                    return int.TryParse(value, out _);
                case ViewParameterType.Double:
                    return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
                case ViewParameterType.Enum:
                    //Several values are separated by '|' (e.g. tabs to show)
                    var values = parameter.EnumValues;
                    if (values.Contains(value) || value.Split('|').All(i => values.Contains(i))) return true;
                    return !parameter.UseOnlyEnumValues && ReportCodeGuard.IsPlainValue(value);
                default:
                    return !ReportCodeGuard.HasActiveHtml(value);
            }
        }

        /// <summary>
        /// Update a view parameter from the result page: only the parameters changed by the page (see <see cref="UserViewParameters"/>) or of the result options panel, an exception is thrown for another parameter or for an invalid value
        /// </summary>
        public void UpdateViewParameter(string viewId, string parameterName, string parameterValue, bool resultOption)
        {
            ReportView view = ExecutionView.GetView(viewId);
            if (view != null)
            {
                Parameter parameter = null;
                if (resultOption)
                {
                    //Update from result options
                    parameter = ResultOptionParameters.FirstOrDefault(i => i.ResultOptionName == parameterName);
                }
                else
                {
                    if (!UserViewParameters.Contains(parameterName)) throw new Exception("Incorrect action");
                    parameter = view.Parameters.FirstOrDefault(i => i.Name == parameterName);
                }
                if (parameter != null)
                {
                    if (!isUserParameterValue(parameter, parameterValue)) throw new Exception("Incorrect parameter value");
                    parameter.Value = parameterValue;
                }
            }
        }

        List<Parameter> _resultOptionParameters;
        /// <summary>
        /// List of parameters displayed in the result options panel (tabs to show and renderer options)
        /// </summary>
        [XmlIgnore]
        public List<Parameter> ResultOptionParameters
        {
            get
            {
                if (_resultOptionParameters == null)
                {
                    _resultOptionParameters = new List<Parameter>();
                    //Add generic parameters
                    var tabsParameter = new Parameter() { ResultOptionName = Parameter.ResultOptionNameTabs, ResultOptionDisplayName = Translate("Tabs to show") };
                    tabsParameter.Enums = (from v in AllViews.Where(i => i.TemplateName == ReportViewTemplate.TabPageName && i.Enabled) select v.Name).ToArray();
                    if (tabsParameter.Enums.Length > 0) _resultOptionParameters.Add(tabsParameter);

                    //Add parameters from renderers
                    var paramList = ExecutionView.Parameters.Where(i => i.ShowInResultOptions).ToList();
                    foreach (var p in paramList)
                    {
                        p.ResultOptionName = "HTML " + p.Name;
                        p.ResultOptionDisplayName = Translate(p.DisplayName);
                    }
                    _resultOptionParameters.AddRange(paramList);

                    addOptionParametersFromRenderer(_resultOptionParameters, ExecutionView.ExcelRenderer);
                    addOptionParametersFromRenderer(_resultOptionParameters, ExecutionView.PDFRenderer);
                    addOptionParametersFromRenderer(_resultOptionParameters, ExecutionView.HTML2PDFRenderer);
                    addOptionParametersFromRenderer(_resultOptionParameters, ExecutionView.CSVRenderer);
                    addOptionParametersFromRenderer(_resultOptionParameters, ExecutionView.TextRenderer);
                    addOptionParametersFromRenderer(_resultOptionParameters, ExecutionView.JsonRenderer);
                    addOptionParametersFromRenderer(_resultOptionParameters, ExecutionView.XMLRenderer);
                }
                return _resultOptionParameters;
            }
        }

        void addOptionParametersFromRenderer(List<Parameter> parameters, RootRenderer renderer)
        {
            var paramList = renderer.Parameters.Where(i => i.ShowInResultOptions).ToList();
            foreach (var p in paramList)
            {
                p.ResultOptionName = $"{renderer.GetRenderType()} " + p.Name;
                p.ResultOptionDisplayName = $"({Translate(renderer.GetRenderDisplayType())}) " + Translate(p.DisplayName);
            }
            parameters.AddRange(paramList);
        }

        /// <summary>
        /// Check that at least one prompted value is not empty for the report. Set validation errors and cancel the report if not.
        /// </summary>
        public void CheckOnePromptedValue()
        {
            if (!ExecutionPromptedRestrictions.Exists(i => i.HasValue))
            {
                foreach (var restr in ExecutionPromptedRestrictions.Where(i => !i.HasValue).OrderBy(i => i.SortOrder))
                {
                    restr.ValidationErrors = Translate("Please enter at least a value");
                    break;
                }
                Cancel = true;
            }
        }

        /// <summary>
        /// Check that all prompted values are not empty for the report. Set validation errors and cancel the report if not.
        /// </summary>
        public void CheckAllPromptedValues()
        {
            foreach (var restr in ExecutionPromptedRestrictions.Where(i => !i.HasValue))
            {
                restr.ValidationErrors = Translate("Please enter a value");
                Cancel = true;
            }
        }

        /// <summary>
        /// Object that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public object Tag;

        /// <summary>
        /// Object that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public object Tag2;

        /// <summary>
        /// Object that can be used at run-time to carry a structured result of the report,
        /// e.g. consumed by a parent report or a test/audit harness. Dedicated, clearly-named
        /// counterpart of <see cref="Tag"/>/<see cref="Tag2"/> for report results.
        /// </summary>
        [XmlIgnore]
        public object ResultTag;

        /// <summary>
        /// Object that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public object Tag3;

        /// <summary>
        /// Object that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public object Tag4;

        /// <summary>
        /// Object that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public object Tag5;

        /// <summary>
        /// String that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public string StringTag;

        /// <summary>
        /// String that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public string StringTag2;

        /// <summary>
        /// String that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public string StringTag3;

        /// <summary>
        /// String that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public string StringTag4;

        /// <summary>
        /// String that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public string StringTag5;

        /// <summary>
        /// Helper to find a view from its identifier
        /// </summary>
        public ReportView FindView(List<ReportView> views, string guid)
        {
            ReportView result = null;
            foreach (var view in views)
            {
                if (view.GUID == guid)
                {
                    result = view;
                    break;
                }
                if (view.Views.Count > 0) result = FindView(view.Views, guid);

                if (result != null) break;
            }
            return result;
        }

        /// <summary>
        /// Helper to find a view from its name
        /// </summary>
        public ReportView FindViewFromName(List<ReportView> views, string name)
        {
            ReportView result = null;
            foreach (var view in views)
            {
                if (view.Name == name)
                {
                    result = view;
                    break;
                }
                result = FindViewFromName(view.Views, name);

                if (result != null) break;
            }
            return result;
        }

        void fillFullTaskList(List<ReportTask> tasks, List<ReportTask> result)
        {
            foreach (var task in tasks.OrderBy(i => i.SortOrder))
            {
                result.Add(task);
                fillFullTaskList(task.Tasks, result);
            }
        }

        /// <summary>
        /// Helper to list of all the tasks of the report
        /// </summary>
        [XmlIgnore]
        public List<ReportTask> AllTasks
        {
            get
            {
                var result = new List<ReportTask>();
                fillFullTaskList(Tasks, result);
                return result;
            }
        }


        void fillFullViewList(List<ReportView> views, List<ReportView> result)
        {
            foreach (var view in views.OrderBy(i => i.SortOrder))
            {
                result.Add(view);
                fillFullViewList(view.Views, result);
            }
        }

        /// <summary>
        /// Helper to list of all the views of the report
        /// </summary>
        [XmlIgnore]
        public List<ReportView> AllViews
        {
            get
            {
                var result = new List<ReportView>();
                fillFullViewList(Views, result);
                return result;
            }
        }


        /// <summary>
        /// Helper to get the a view from its execution id
        /// </summary>
        public ReportView GetViewFromExecId(string viewId)
        {
            return AllViews.FirstOrDefault(i => i.ViewId == viewId);
        }

        /// <summary>
        /// Helper to find a view from its template name
        /// </summary>
        public ReportView FindViewFromTemplate(List<ReportView> views, string templateName)
        {
            ReportView result = null;
            foreach (var view in views)
            {
                if (view.TemplateName == templateName)
                {
                    result = view;
                    break;
                }
                result = FindViewFromTemplate(view.Views, templateName);

                if (result != null) break;
            }
            if (result != null) result.InitParameters(false);
            return result;
        }

        /// <summary>
        /// Cancel the report execution
        /// </summary>
        public void CancelExecution()
        {
            int cnt = 30;
            while (--cnt >= 0 && IsExecuting)
            {
                Cancel = true;
                Thread.Sleep(1000);
            }
        }

        readonly object _logLock = new object();

        /// <summary>
        /// Log Interface implementation
        /// </summary>
        public void LogMessage(string message, params object[] args)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(message.Trim()) || args.Length != 0)
                {
                    var msg = string.Format("{0} ({1}) {2}\r\n", DateTime.Now.ToLongTimeString(), Thread.CurrentThread.ManagedThreadId, (args.Length == 0 ? message : string.Format(message, args)));
                    Debug.WriteLine(msg);
                    //Models may log from several threads (queries executed in parallel)
                    lock (_logLock)
                    {
                        ExecutionMessages += msg;
                        if (ExecutionInitiator != null) ExecutionInitiator.ExecutionMessages += msg;
                    }
                }
            }
            catch (Exception ex)
            {
                ExecutionMessages += string.Format("Error logging {0}\r\n{1}\r\n", message, ex.Message);
            }
        }

        /// <summary>
        /// Helper to get a report model from its name
        /// </summary>
        public ReportModel GetReportModel(string modelName)
        {
            return Models.FirstOrDefault(i => i.Name == modelName);
        }

        /// <summary>
        /// True if being shown in companion
        /// </summary>
        [XmlIgnore]
        public bool SkipExternalViewer { get; set; } = false;

        #region Translation Helpers

        string TranslationFilePath
        {
            get
            {
                return FilePath.Replace(Repository.ReportsFolder, "").Replace(Repository.SubReportsFolder, string.Format("{1}..{1}{0}", Path.GetFileNameWithoutExtension(Repository.SubReportsFolder), Path.DirectorySeparatorChar));
            }
        }

        TaskHelper _taskHelper = null;
        /// <summary>
        /// Default task helper for the report
        /// </summary>
        public TaskHelper TaskHelper
        {
            get
            {
                if (_taskHelper == null) _taskHelper = new TaskHelper(new ReportTask() { Report = this });
                return _taskHelper;
            }
        }

        //Helpers for translations

        /// <summary>
        /// Repository Translate using the ReportViewName context
        /// </summary>
        public string TranslateRepository(string context, string instance, string reference)
        {
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, context, instance, reference);
        }

        /// <summary>
        /// Translate using the ReportDisplayName context
        /// </summary>
        public string TranslateDisplayName(string displayName)
        {
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "ReportDisplayName", TranslationFilePath, displayName);
        }

        /// <summary>
        /// Translate using the ReportViewName context
        /// </summary>
        public string TranslateViewName(string viewName)
        {
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "ReportViewName", TranslationFilePath, viewName);
        }

        /// <summary>
        /// Translate using the ReportOutputName context
        /// </summary>
        public string TranslateOutputName(string outputName)
        {
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "ReportOutputName", TranslationFilePath, outputName);
        }

        /// <summary>
        /// Translate using the ReportGeneral context
        /// </summary>
        public string TranslateGeneral(string reference)
        {
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "ReportGeneral", TranslationFilePath, reference);
        }

        /// <summary>
        /// Translate using the Element context
        /// </summary>
        public string TranslateElement(ReportElement element, string reference)
        {
            if (string.IsNullOrEmpty(element.MetaColumnGUID)) return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "Element", element.DisplayNameEl, reference);
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "Element", element.MetaColumn.Category + '.' + element.DisplayNameEl, reference);
        }

        /// <summary>
        /// Translate the effective description of an Element in the execution culture (semantic layer, shown as a result header tooltip)
        /// </summary>
        public string TranslateElementDescription(ReportElement element)
        {
            var description = element.EffectiveDescription;
            if (string.IsNullOrEmpty(description)) return description;
            var instance = string.IsNullOrEmpty(element.MetaColumnGUID) ? element.DisplayNameEl : element.MetaColumn.Category + '.' + element.DisplayNameEl;
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "ElementDescription", instance, description);
        }

        /// <summary>
        /// Translate the link text of the MetaColumn of an Element in the execution culture (values shown as a link)
        /// </summary>
        public string TranslateElementLinkText(ReportElement element)
        {
            var linkText = element.MetaColumn?.LinkText;
            if (string.IsNullOrEmpty(linkText)) return linkText;
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "ElementLinkText", element.MetaColumn.Category + '.' + element.DisplayNameEl, linkText);
        }

        /// <summary>
        /// Translate using the Enum context
        /// </summary>
        public string TranslateEnumValue(MetaEnum instance, string reference)
        {
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "Enum", instance.Name, reference);
        }

        /// <summary>
        /// Translate the description of an enumerated value using the EnumValueDescription context (the description is not translated if the list is not translated)
        /// </summary>
        public string TranslateEnumValueDescription(MetaEnum instance, string description)
        {
            if (string.IsNullOrEmpty(description) || !instance.Translate) return description;
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "EnumValueDescription", instance.Name, description);
        }


        /// <summary>
        /// Translate the enum message using the EnumMessage context
        /// </summary>
        public string EnumMessage(MetaEnum instance)
        {
            return Repository.RepositoryTranslate(ExecutionView.CultureInfo.TwoLetterISOLanguageName, "EnumMessage", instance.Name, instance.Message);
        }
        #endregion

        #region Log

        /// <summary>
        /// Log the report execution in the Log repository folder
        /// </summary>
        public void LogExecution()
        {
            try
            {
                var message = ExecutionMessages;
                if (!string.IsNullOrEmpty(ExecutionErrors)) message += string.Format("\r\nError Message:\r\n{0}\r\n", ExecutionErrors);
                if (!string.IsNullOrEmpty(ExecutionErrorStackTrace)) message += string.Format("\r\nError Stack Trace:\r\n{0}\r\n", ExecutionErrorStackTrace);
                string log = string.Format("********************\r\nExecution of '{0}' from {1} {2} to {3} {4}\r\n{5}********************\r\n", FilePath, ExecutionStartDate.ToShortDateString(), ExecutionStartDate.ToLongTimeString(), DateTime.Now.ToShortDateString(), DateTime.Now.ToLongTimeString(), message);
                Helper.WriteDailyLog(Helper.DailyLogExecutions, Repository.LogsFolder, Repository.Configuration.LogDays, log);
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("LogExecution", ex);
            }
        }

        #endregion
    }

    /// <summary>
    /// Information of a report file for the web listing (see Report.GetListingInfo)
    /// </summary>
    public class ReportListingInfo
    {
        /// <summary>
        /// The report Kind is Task
        /// </summary>
        public bool IsTask;

        /// <summary>
        /// The report defines at least one schedule
        /// </summary>
        public bool HasSchedule;

        /// <summary>
        /// Number of root views executable from the web, except the main view
        /// </summary>
        public int OtherWebViews;

        /// <summary>
        /// Outputs of the report: public execution and user name
        /// </summary>
        public List<(bool publicExec, string userName)> Outputs = new List<(bool publicExec, string userName)>();

        /// <summary>
        /// True if the panel 'Views and outputs' proposes another view or an output to the user (same rule as the Web Report Server)
        /// </summary>
        public bool HasViewOrOutputChoice(bool canExecuteOutputs, string userName)
        {
            return OtherWebViews > 0 || (canExecuteOutputs && Outputs.Exists(i => i.publicExec || string.IsNullOrEmpty(i.userName) || i.userName == userName));
        }
    }
}
