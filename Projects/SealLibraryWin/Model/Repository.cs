//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Seal.Helpers;
using System.Globalization;
using System.Data;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Xml;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

using Microsoft.CodeAnalysis;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis.Text;
using System.Xml.Serialization;


#if WINDOWS
using System.Windows.Forms;
using System.Drawing;
#endif

namespace Seal.Model
{
    /// <summary>
    /// The Repository class defines all the default values, configurations and security of the application and contains the current MetaSource and OutputDevice objects .
    /// </summary>
    public class Repository
    {
        /// <summary>
        /// Root product name
        /// </summary>
        public const string SealRootProductName = "Seal";
        /// <summary>
        /// File extension of the configuration files (devices, schedules)
        /// </summary>
        public const string SealConfigurationFileExtension = "scfx";
        /// <summary>
        /// File extension of the report files
        /// </summary>
        public const string SealReportFileExtension = "srex";
        /// <summary>
        /// File extension of the report shortcut files
        /// </summary>
        public const string SealReportShortcutFileExtension = "srln";
        /// <summary>
        /// Name of the Task Scheduler executable
        /// </summary>
        public const string SealTaskScheduler = "SealTaskScheduler.exe";
        /// <summary>
        /// Name of the Report Designer executable
        /// </summary>
        public const string SealReportDesigner = "SealReportDesigner.exe";
        /// <summary>
        /// Name of the Server Manager executable
        /// </summary>
        public const string SealServerManager = "SealServerManager.exe";
        /// <summary>
        /// Name of the default repository directory created in the common application data folder
        /// </summary>
        public const string SealDefaultRepository = "Seal Report Repository";
        /// <summary>
        /// Keyword replaced by the repository root path
        /// </summary>
        public const string SealRepositoryKeyword = "%SEALREPOSITORY%";
        /// <summary>
        /// Keyword replaced by the repository Reports folder path
        /// </summary>
        public const string SealReportsRepositoryKeyword = "%SEALREPORTSREPOSITORY%";
        /// <summary>
        /// Keyword replaced by the personal folder path of the user
        /// </summary>
        public const string SealPersonalRepositoryKeyword = "%SEALPERSONALREPOSITORY%";
        /// <summary>
        /// Prefix of the keyword replaced by the value of a variable of the server configuration: '%VAR:Name%'
        /// </summary>
        public const string SealVariableKeywordPrefix = "%VAR:";
        /// <summary>
        /// Keyword replaced by the report display name
        /// </summary>
        public const string SealReportDisplayNameKeyword = "%SEALREPORTDISPLAYNAME%";
        /// <summary>
        /// Alternate keyword replaced by the report display name
        /// </summary>
        public const string SealReportDisplayNameKeyword2 = "{Report Name}";
        /// <summary>
        /// Keyword prefix used in the SQL to define a common restriction
        /// </summary>
        public const string CommonRestrictionKeyword = "{CommonRestriction_";
        /// <summary>
        /// Keyword prefix used in the SQL to define a common value
        /// </summary>
        public const string CommonValueKeyword = "{CommonValue_";
        /// <summary>
        /// Keyword used in the SQL of a dynamic enumerated list to specify the filter typed by the user
        /// </summary>
        public const string EnumFilterKeyword = "{EnumFilter";
        /// <summary>
        /// Keyword prefix used in the SQL of a dynamic enumerated list to specify the values selected in another enumerated list (dependencies)
        /// </summary>
        public const string EnumValuesKeyword = "{EnumValues_";
        /// <summary>
        /// Keyword used in the 'SQL Select Statement for selected values' of an enumerated list loaded on demand to specify the identifiers of the selected values
        /// </summary>
        public const string EnumSelectedKeyword = "{EnumSelected";
        /// <summary>
        /// Name used for a join having an automatic name
        /// </summary>
        public const string JoinAutoName = "<AutomaticJoinName>";


        //appsettings.json
        /// <summary>
        /// Name of the Seal configuration section in appsettings.json
        /// </summary>
        public const string SealConfigurationSectionKeyword = "SealConfiguration";
        /// <summary>
        /// Name of the key defining the repository path in appsettings.json
        /// </summary>
        public const string SealConfigurationRepositoryPathKeyword = "RepositoryPath";
        /// <summary>
        /// Name of the key defining the maximum working set in appsettings.json
        /// </summary>
        public const string SealConfigurationMaxWorkingSetKeyword = "MaxWorkingSet";

        //core installation subdirectory
        /// <summary>
        /// Name of the sub-directory containing the core installation binaries
        /// </summary>
        public const string CoreInstallationSubDirectory = "Core";

        /// <summary>
        /// Static lock object used to synchronize repository initialization and result file path generation
        /// </summary>
        public static object PathLock = new object();

        /// <summary>
        /// Name of the temporary directory used for the web publication
        /// </summary>
        public const string SealWebPublishTemp = "temp";

        /// <summary>
        /// Repository path got from the configuration file
        /// </summary>
        public static string RepositoryConfigurationPath = "";

        /// <summary>
        /// Current path
        /// </summary>
        public string RepositoryPath { get; private set; }

        /// <summary>
        /// Product version: only the 3 first numbers are used (e.g. 10.1.0), the revision is always 0
        /// </summary>
        public static string ProductVersion
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
            }
        }

        /// <summary>
        /// Build of the product: start of the git commit of the sources (8 characters) written by the .NET SDK in the informational version of the assembly, null if unknown.
        /// Local changes not committed at the build time are not reflected.
        /// </summary>
        public static string ProductBuild
        {
            get
            {
                var informational = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                var index = informational?.IndexOf('+') ?? -1;
                if (index < 0 || index == informational.Length - 1) return null;
                var build = informational.Substring(index + 1);
                return build.Length > 8 ? build.Substring(0, 8) : build;
            }
        }

        /// <summary>
        /// Product version with its build if known, e.g. '10.3.0+ca3e9862'
        /// </summary>
        public static string ProductVersionWithBuild
        {
            get
            {
                var build = ProductBuild;
                return string.IsNullOrEmpty(build) ? ProductVersion : ProductVersion + "+" + build;
            }
        }

        /// <summary>
        /// Product2 version
        /// </summary>
        public static string ProductAdditionalInfo = "";

        /// <summary>
        /// The SealTaskScheduler executable full path
        /// </summary>
        public string SealTaskSchedulerPath
        {
            get
            {
#if DEBUG
                return Path.Combine($@"C:\_dev\Seal-Report\Projects\SealTaskScheduler\bin\Debug\net{Environment.Version.Major}.0", SealTaskScheduler);
#else
                return Path.Combine(Configuration.InstallationDirectory + "\\" + CoreInstallationSubDirectory, SealTaskScheduler);
#endif
            }
        }

#if WINDOWS
        /// <summary>
        /// Product icon
        /// </summary>
        public static Icon ProductIcon
        {
            get { return IsServerManager ? Properties.Resources.serverManager : Properties.Resources.reportDesigner; }
        }


        /// <summary>
        /// Is Server Manager
        /// </summary>
        public static bool IsServerManager = false;

#endif

        /// <summary>
        /// True if a license file is present but invalid
        /// </summary>
        public bool LicenseInvalid = false;

        private string _licenseText = null;
        /// <summary>
        /// License text
        /// </summary>
        public string LicenseText
        {
            get
            {
                if (_licenseText == null)
                {
                    _licenseText = "";
                    //Get current licenses
                    string licensePath = Path.Combine(Instance.SettingsFolder, "License.srl");
                    _licenseText = Helper.GetLicenseText(licensePath, out bool licenseInvalid);
                    LicenseInvalid = licenseInvalid;
                }
                return _licenseText;
            }
        }

        /// <summary>
        /// List of MetaSource in the repository
        /// </summary>
        public List<MetaSource> Sources { get; private set; } = new List<MetaSource>();

        /// <summary>
        /// List of OutputDevice in the repository
        /// </summary>
        public List<OutputDevice> Devices { get; private set; } = new List<OutputDevice>();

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
        /// Object that can be used at run-time for any purpose
        /// </summary>
        [XmlIgnore]
        public object Tag3;


        void initCultureSeparators()
        {
            if (!string.IsNullOrEmpty(Configuration.NumberGroupSeparator)) _cultureInfo.NumberFormat.NumberGroupSeparator = Configuration.NumberGroupSeparator;
            if (!string.IsNullOrEmpty(Configuration.NumberDecimalSeparator)) _cultureInfo.NumberFormat.NumberDecimalSeparator = Configuration.NumberDecimalSeparator;
            if (!string.IsNullOrEmpty(Configuration.DateSeparator)) _cultureInfo.DateTimeFormat.DateSeparator = Configuration.DateSeparator;
            if (!string.IsNullOrEmpty(Configuration.TimeSeparator)) _cultureInfo.DateTimeFormat.TimeSeparator = Configuration.TimeSeparator;
        }

        CultureInfo _cultureInfo = null;
        /// <summary>
        /// Default CultureInfo
        /// </summary>
        public CultureInfo CultureInfo
        {
            get
            {
                if (_cultureInfo == null)
                {
                    if (!string.IsNullOrEmpty(Configuration.DefaultCulture))
                    {
                        _cultureInfo = CultureInfo.GetCultures(CultureTypes.AllCultures).FirstOrDefault(i => i.EnglishName == Configuration.DefaultCulture);
                    }
                    if (_cultureInfo == null)
                    {
                        _cultureInfo = CultureInfo.CurrentCulture;
                        if (_cultureInfo.TwoLetterISOLanguageName == "iv") _cultureInfo = new CultureInfo("en");
                    }
                    _cultureInfo = new CultureInfo(_cultureInfo.Name); //Make the instance writable

                    initCultureSeparators();
                }
                return _cultureInfo;
            }
        }

        /// <summary>
        /// Short Date format for MomentJS
        /// </summary>
        public string MomentJSShortDateFormat
        {
            get
            {
                return Helper.ToMomentJSFormat(CultureInfo, CultureInfo.DateTimeFormat.ShortDatePattern);
            }
        }

        /// <summary>
        /// Short Date Time format for MomentJS
        /// </summary>
        public string MomentJSShortDateTimeFormat
        {
            get
            {
                return Helper.ToMomentJSFormat(CultureInfo, CultureInfo.DateTimeFormat.ShortDatePattern + ' ' + CultureInfo.DateTimeFormat.LongTimePattern);
            }
        }

        /// <summary>
        /// Short Date format for the Flatpickr date/time picker
        /// </summary>
        public string FlatpickrShortDateFormat
        {
            get
            {
                return Helper.ToFlatpickrFormat(CultureInfo, CultureInfo.DateTimeFormat.ShortDatePattern);
            }
        }

        /// <summary>
        /// Short Date Time format for the Flatpickr date/time picker
        /// </summary>
        public string FlatpickrShortDateTimeFormat
        {
            get
            {
                return Helper.ToFlatpickrFormat(CultureInfo, CultureInfo.DateTimeFormat.ShortDatePattern + ' ' + CultureInfo.DateTimeFormat.LongTimePattern);
            }
        }

        /// <summary>
        /// Set culture from a name, returns true if the change is done.
        /// </summary>
        public bool SetCultureInfo(string cultureName)
        {
            bool result = false;
            try
            {
                var newCulture = CultureInfo.GetCultures(CultureTypes.AllCultures).FirstOrDefault(i => i.EnglishName == cultureName);
                if (newCulture == null) newCulture = CultureInfo.GetCultures(CultureTypes.AllCultures).FirstOrDefault(i => i.Name == cultureName);
                if (newCulture != null)
                {
                    result = true;
                    _cultureInfo = new CultureInfo(newCulture.Name);
                    _jsTranslations = null;
                    initCultureSeparators();
                }
            }
            catch { }

            return result;
        }

        /// <summary>
        /// Reset the culture to the default one of the configuration
        /// </summary>
        public void ResetCultureInfo()
        {
            var currentName = _cultureInfo?.Name;
            _cultureInfo = null;
            if (CultureInfo.Name != currentName) _jsTranslations = null;
        }

        SealServerConfiguration _configuration = null;
        /// <summary>
        /// Current configuration
        /// </summary>
        public SealServerConfiguration Configuration
        {
            get
            {
                if (_configuration == null)
                {
                    _configuration = SealServerConfiguration.LoadFromFile(ConfigurationPath, true);
                    if (_configuration == null)
                    {
                        _configuration = new SealServerConfiguration();
                        _configuration.InitDefaultKeyValues();
                    }
                    _configuration.Repository = this;
                }
                return _configuration;
            }
            set
            {
                _configuration = value;
            }
        }

        /// <summary>
        /// True if the Seal Scheduler is used instead of the Windows Tasks Scheduler
        /// </summary>
        public bool UseSealScheduler
        {
            get
            {
                return Configuration.SchedulerMode != SchedulerMode.Windows;
            }
        }

        /// <summary>
        /// Forces a configuration reload
        /// </summary>
        public void ReloadConfiguration()
        {
            _configuration = null;
        }

        Seal.AI.AIServerConfiguration _aiConfiguration = null;
        readonly object _aiConfigurationLock = new object();
        /// <summary>
        /// Current AI configuration (providers, tools, agents). Automatically reloaded if the configuration file is modified (no web server recycle required).
        /// </summary>
        public Seal.AI.AIServerConfiguration AIConfiguration
        {
            get
            {
                lock (_aiConfigurationLock)
                {
                    if (_aiConfiguration != null && _aiConfiguration.MustReload(AIConfigurationPath)) _aiConfiguration = null;
                    if (_aiConfiguration == null)
                    {
                        _aiConfiguration = Seal.AI.AIServerConfiguration.LoadFromFile(AIConfigurationPath, true);
                        if (_aiConfiguration == null) _aiConfiguration = new Seal.AI.AIServerConfiguration();
                        _aiConfiguration.Repository = this;
                    }
                    return _aiConfiguration;
                }
            }
            set { _aiConfiguration = value; }
        }

        /// <summary>
        /// Forces an AI configuration reload
        /// </summary>
        public void ReloadAIConfiguration()
        {
            _aiConfiguration = null;
        }

        SealSecurity _security = null;

        /// <summary>
        /// Current security
        /// </summary>
        public SealSecurity Security
        {
            get
            {
                if (_security == null)
                {
                    _security = SealSecurity.LoadFromFile(SecurityPath, false);
                    if (_security == null) _security = new SealSecurity();
                    _security.Repository = this;
                }
                return _security;
            }
            set { _security = value; }
        }

        /// <summary>
        /// Forces a security reload for Web
        /// </summary>
        public void ReloadSecurity()
        {
            _security = null;
        }

        static string FindDebugRepository(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 2) return null;

            string result = Path.Combine(Path.GetDirectoryName(path), "Repository");
            if (Directory.Exists(result)) return result;
            return null;
        }


        /// <summary>
        /// Find the current repository path (normally defined in the .config file)
        /// </summary>
        /// <returns></returns>
        public static string FindRepository()
        {
            string path = RepositoryConfigurationPath;
#if DEBUG
            //Try to get the Repository from the dev env.
            path = Path.GetDirectoryName(typeof(Report).Assembly.Location.Replace("file:///", ""));
            while (Path.GetPathRoot(path) != path)
            {
                string newPath = FindDebugRepository(path);
                if (newPath != null)
                {
                    path = newPath;
                    break;
                }
                path = Path.GetDirectoryName(path);
            }
            if (!Directory.Exists(path) || (!path.StartsWith(@"\\") && path == Path.GetPathRoot(path))) path = RepositoryConfigurationPath;
#endif
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                //Missing repository, try in wwwroot (to easy Azure deployment...)
                path = DefaultRepository;
                if (!Directory.Exists(path) || path == Path.GetPathRoot(path))
                {
                    //Set default
                    if (!Directory.Exists(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData))) Directory.CreateDirectory(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
                    path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), SealDefaultRepository);
                }
            }
            return path;
        }

        /// <summary>
        /// Name of the default relative repository directory, used as a fallback when no repository path is configured (e.g. under wwwroot for Azure deployments)
        /// </summary>
        public static string DefaultRepository
        {
            get
            {
                return "Repository";
            }
        }


        static Repository _instance = null;
        /// <summary>
        /// A general static instance of the repository
        /// </summary>
        public static Repository Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Create();
                }
                return _instance;
            }
        }

        /// <summary>
        /// Force a reload of the repository Instance
        /// </summary>
        public static Repository ReloadInstance()
        {
            {
                _instance = Create();
                return Instance;
            }
        }

        /// <summary>
        /// True if the static repository Instance has been created
        /// </summary>
        public static bool IsInstanceCreated
        {
            get
            {
                return _instance != null;
            }
        }

        /// <summary>
        /// Creates a basic repository from the configured repository path, the first one created becomes the default Instance
        /// </summary>
        public static Repository Create()
        {
            var result = Create(FindRepository());
            //Assign default instance
            if (_instance == null) _instance = result;
            return result;
        }

        /// <summary>
        /// Creates a basic repository from a given path. The default Instance is not assigned: several repositories can be handled by the same process.
        /// </summary>
        public static Repository Create(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) throw new Exception(string.Format("Unable to find or create a Repository from '{0}'. Please check your configuration file or copy your repository files in '{1}'.", string.IsNullOrEmpty(path) ? RepositoryConfigurationPath : path, Repository.DefaultRepository));

            var result = new Repository();
            result.Init(path);
            return result;
        }

        /// <summary>
        /// Creates a basic repository: properties are shared or cloned for performance reasons
        /// </summary>
        public Repository CreateFast()
        {
            //check if some files have changed, in this case -> full reload
            if (MustReload()) return Create(RepositoryPath);

            //Fast load
            Repository result = null;
            string path = RepositoryPath;
            if (Directory.Exists(path))
            {
                result = new Repository();
                //Just clone the sources as connections and enums can be updated
                //The objects of the Data Source References are not cloned: InitReferences shares them again from the cloned referenced sources
                result.Sources = Sources.Select(i => i.CloneOwnObjects()).ToList();
                foreach (var source in result.Sources) source.InitReferences(result);
                //Others collections should remain static/unchanged an can be shared...
                result._translations = Translations;
                result.Devices = Devices;
                result._configuration = Configuration;
                result.RepositoryPath = path;
                //plus defaults...
                result._cultureInfo = new CultureInfo(CultureInfo.Name);
                result.initCultureSeparators();
            }
            return result;
        }

        /// <summary>
        /// True is Assemblies have been loaded. Can be set to true at startup to disable Assemblies load.
        /// </summary>
        public static bool AssembliesLoaded = false;

        /// <summary>
        /// True is Dynamic Assemblies have been loaded. Can be set to true at startup to disable Dynamic Assemblies load.
        /// </summary>
        public static bool DynamicAssembliesLoaded = false;

        /// <summary>
        /// Init the repository from a given path
        /// </summary>
        public void Init(string path)
        {
            RepositoryPath = path;
            RepositoryServer.ViewsFolder = ViewsFolder;
            RepositoryServer.TableTemplatesFolder = TableTemplatesFolder;
            RepositoryServer.TaskTemplatesFolder = TaskTemplatesFolder;

            CheckFolders();

            //Alternate temporary directories
            if (!string.IsNullOrEmpty(Configuration.AlternateTempDirectory))
            {
                var tempDir = ReplaceRepositoryKeyword(Configuration.AlternateTempDirectory);
                if (!Directory.Exists(tempDir)) Directory.CreateDirectory(tempDir);
                RazorEngine.Engine.AlternateTemporaryDirectory = tempDir;
                FileHelper.AlternateTemporaryDirectory = tempDir;
            }

            //Razor cache directory
            if (Configuration.EnableRazorCache)
            {
                RazorHelper.RazorCacheDirectory = Configuration.IsUsingSealLibraryWin ? RazorCacheWinFolder : RazorCacheNetFolder;
            }

            //Optional Razor script validation (defense-in-depth). Off by default; a host app may set its own Validator beforehand, which then wins.
            if (Configuration.EnableRazorScriptValidation && RazorHelper.Validator == null)
            {
                //Forbidden tokens are edited as a multi-line list: one substring per line, // lines are comments
                var forbiddenTokens = (Configuration.RazorForbiddenTokens ?? "")
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(i => i.Trim())
                    .Where(i => i.Length > 0 && !i.StartsWith("//"));
                RazorHelper.Validator = new DefaultScriptValidator(forbiddenTokens);
            }

            //Data sources
            if (Sources.Count == 0)
            {
                foreach (var file in GetConfigurationFiles(SourcesFolder))
                {
                    try
                    {
                        var source = MetaSource.LoadFromFile(file);
                        Sources.Add(source);
                    }
                    catch (Exception ex)
                    {
                        Helper.WriteLogException("Repository.Init: OutputEmailDevice", ex);
                    }
                }

                foreach (var source in Sources)
                {
                    source.InitReferences(this);
                }
            }

            if (Devices.Count == 0)
            {
                //Devices, add a default folder device, then the other devices
                Devices.Add(OutputFolderDevice.Create());
                foreach (var file in GetConfigurationFiles(DevicesEmailFolder))
                {
                    try
                    {
                        Devices.Add(OutputEmailDevice.LoadFromFile(file, true));
                    }
                    catch (Exception ex)
                    {
                        Helper.WriteLogException("Repository.Init: OutputEmailDevice", ex);
                    }
                }
                foreach (var file in GetConfigurationFiles(DevicesFileServerFolder))
                {
                    try
                    {
                        Devices.Add(OutputFileServerDevice.LoadFromFile(file, true));
                    }
                    catch (Exception ex)
                    {
                        Helper.WriteLogException("Repository.Init: OutputFileServerDevice", ex);
                    }
                }
                foreach (var file in GetConfigurationFiles(DevicesSharePointFolder))
                {
                    try
                    {
                        Devices.Add(OutputSharePointDevice.LoadFromFile(file, true));
                    }
                    catch (Exception ex)
                    {
                        Helper.WriteLogException("Repository.Init: OutputSharePointDevice", ex);
                    }
                }
            }

            lock (PathLock)
            {
                if (!AssembliesLoaded)
                {
                    //Load extra assemblies defined in Repository, then the extensions built for the current Seal library (Extensions\Net for the Web Server, Extensions\Win for the Windows applications)
                    foreach (var assembly in Directory.GetFiles(AssembliesFolder, "*.dll"))
                    {
                        try
                        {
                            Assembly.LoadFrom(assembly);
                        }
                        catch (Exception ex)
                        {
                            Helper.WriteLogException("Repository.Init: Assemblies", ex);
                        }
                    }

                    //The extensions are loaded from a shadow copy: the file installed in the folder is never locked and can be replaced by a setup while the applications are running
                    var extensionsFolder = Configuration.IsUsingSealLibraryWin ? ExtensionsWinFolder : ExtensionsNetFolder;
                    if (Directory.Exists(extensionsFolder))
                    {
                        var extensions = Directory.GetFiles(extensionsFolder, "*.dll");
                        foreach (var extension in extensions)
                        {
                            try
                            {
                                LoadExtensionAssembly(extension);
                            }
                            catch (Exception ex)
                            {
                                Helper.WriteLogException("Repository.Init: Extensions", ex);
                            }
                        }
                        CleanExtensionShadowCopies(extensionsFolder, extensions);
                    }

                    //Add this assembly resolve necessary when executing Razor scripts
                    AppDomain currentDomain = AppDomain.CurrentDomain;
                    currentDomain.AssemblyResolve += new ResolveEventHandler(AssemblyResolve);

                    AssembliesLoaded = true;
                }

                var str = Assembly.Load("System.Data.Common").Location;

                if (!DynamicAssembliesLoaded)
                {
                    //Force the load of every available assembly BEFORE compiling the Dynamics classes.
                    //GetAssemblies() below only sees assemblies already loaded into the AppDomain; .NET loads
                    //lazily, so without this a Dynamics .cs referencing an as-yet-untouched assembly (e.g. Json,
                    //Mongo, SshNet, ScottPlot...) would fail to compile with "type is defined in an assembly that
                    //is not referenced". This is the same complete reference set Razor scripts compile against.
                    RazorHelper.LoadRazorAssemblies();

                    //Load extra dynamic assemblies
                    var csFiles = Directory.GetFiles(DynamicsFolder, "*.cs");
                    var dynamicFolder = Configuration.IsUsingSealLibraryWin ? DynamicsWinFolder : DynamicsNetFolder;
                    foreach (var csFile in csFiles.OrderBy(i => i))
                    {
                        try
                        {
                            var dllPath = Path.Combine(dynamicFolder, Path.GetFileNameWithoutExtension(csFile) + ".dll");
                            if (File.GetLastWriteTime(csFile) > File.GetLastWriteTime(dllPath))
                            {
                                //Compile the file and save the dll
                                var code = File.ReadAllText(csFile);
                                // Compile the code
                                var compilation = CreateDynamicCompilation(Path.GetFileNameWithoutExtension(csFile), code);

                                var symbolsPath = Path.ChangeExtension(dllPath, "pdb");
                                //Portable PDB: the default format (Windows PDB) cannot be written on Linux (error CS0041 'Unexpected error writing debug information')
                                EmitResult result;
                                using (var dllStream = File.Create(dllPath))
                                using (var pdbStream = File.Create(symbolsPath))
                                {
                                    result = compilation.Emit(dllStream, pdbStream, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
                                }
                                if (!result.Success)
                                {
                                    var diag = "";
                                    foreach (var diagnostic in result.Diagnostics)
                                    {
                                        diag += diagnostic.ToString() + "\r\n";
                                    }
                                    if (File.Exists(dllPath)) File.Delete(dllPath);
                                    if (File.Exists(symbolsPath)) File.Delete(symbolsPath);

                                    throw new Exception($"Error compiling '{csFile}':\r\n{diag}");
                                }
                            }
                            Assembly.LoadFrom(dllPath);
                        }
                        catch (Exception ex)
                        {
                            Helper.WriteLogException("Repository.Init: DynamicAssemblies", ex);
                        }
                    }

                    DynamicAssembliesLoaded = true;
                }
            }
        }

        /// <summary>
        /// Create the compilation of a dynamic assembly from the C# code of its file (name is the file name without extension).
        /// Used to build the assembly at startup and to check the syntax in the editor, so both give the same result.
        /// </summary>
        public CSharpCompilation CreateDynamicCompilation(string name, string code)
        {
            var syntaxTree = CSharpSyntaxTree.ParseText(code);

            //Force these basic references
            var refNameSpaces = new[] {
                "System",
                "System.Runtime",
                "System.Collections",
                "System.Linq",
                "System.Globalization",
                "System.Net",
                "System.Security",
                "System.Security.Cryptography",
                "System.Security.Principal.Windows",
                "System.Security.Claims",
                "System.IO",
                "System.Data",
                "System.Data.Common",
                "Microsoft.Data.SqlClient"
            };

            var refs = new List<PortableExecutableReference>();
            foreach (var refNameSpace in refNameSpaces)
            {
                try
                {
                    var refAssembly = Assembly.Load(refNameSpace);
                    refs.Add(MetadataReference.CreateFromFile(refAssembly.Location));
                }
                catch { }
            }

            //The dynamic assemblies are compiled in the order of their file names: the assembly itself and the next ones are not referenced,
            //even if they are already loaded (case of a syntax check done after the startup)
            var dynamicFolder = Configuration.IsUsingSealLibraryWin ? DynamicsWinFolder : DynamicsNetFolder;
            Func<string, bool> isCompiledBefore = location =>
                !string.Equals(Path.GetDirectoryName(location), dynamicFolder, StringComparison.OrdinalIgnoreCase)
                || Comparer<string>.Default.Compare(Path.GetFileNameWithoutExtension(location) + ".cs", name + ".cs") < 0;

            refs = refs.Concat(AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location) && isCompiledBefore(a.Location))
                .Select(a => MetadataReference.CreateFromFile(a.Location)))
            .Distinct().ToList();

            return CSharpCompilation.Create(
                name,
                new[] { syntaxTree },
                refs,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            );
        }

        /// <summary>
        /// Check the C# code of a dynamic assembly without saving it: returns the errors and the warnings located in the code
        /// </summary>
        public List<RazorEngine.Templating.RazorEngineCompilerError> CheckDynamicCompilation(string name, string code)
        {
            var result = new List<RazorEngine.Templating.RazorEngineCompilerError>();
            using (var stream = new MemoryStream())
            {
                foreach (var diagnostic in CreateDynamicCompilation(name, code).Emit(stream).Diagnostics)
                {
                    if (diagnostic.Severity != DiagnosticSeverity.Error && diagnostic.Severity != DiagnosticSeverity.Warning) continue;
                    if (diagnostic.Severity == DiagnosticSeverity.Warning && !diagnostic.Location.IsInSource) continue;
                    var position = diagnostic.Location.GetLineSpan().StartLinePosition;
                    var line = diagnostic.Location.IsInSource ? position.Line + 1 : 0;
                    result.Add(new RazorEngine.Templating.RazorEngineCompilerError(diagnostic.GetMessage(), name + ".cs", line, position.Character + 1, diagnostic.Id, diagnostic.Severity != DiagnosticSeverity.Error, line));
                }
            }
            return result;
        }

        Assembly AssemblyResolve(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name).Name + ".dll";
            string assemblyPath = Path.Combine(AssembliesFolder, name);
            //Extension assemblies and their private dependencies live in the runtime sub-folder (Extensions\Net or Extensions\Win)
            if (!File.Exists(assemblyPath))
            {
                var extensionPath = Path.Combine(Configuration.IsUsingSealLibraryWin ? ExtensionsWinFolder : ExtensionsNetFolder, name);
                if (File.Exists(extensionPath)) return LoadExtensionAssembly(extensionPath);
            }
            //Dynamic assemblies live in the runtime sub-folder (Net/Win); fall back to the Dynamics root for back-compat
            if (!File.Exists(assemblyPath)) assemblyPath = Path.Combine(Configuration.IsUsingSealLibraryWin ? DynamicsWinFolder : DynamicsNetFolder, name);
            if (!File.Exists(assemblyPath)) assemblyPath = Path.Combine(DynamicsFolder, name);
            if (!File.Exists(assemblyPath)) return null;
            Assembly assembly = Assembly.LoadFrom(assemblyPath);
            return assembly;
        }

        /// <summary>
        /// Name of the sub-folder of an Extensions folder holding the shadow copies of the extension assemblies
        /// </summary>
        public const string ExtensionsShadowFolderName = "Shadow";

        /// <summary>
        /// Shadow copy folder of an extension assembly: one sub-folder per version of the file (last modification and size)
        /// </summary>
        static string GetExtensionShadowFolder(string extensionPath)
        {
            var info = new FileInfo(extensionPath);
            return Path.Combine(info.DirectoryName, ExtensionsShadowFolderName, $"{info.LastWriteTimeUtc.Ticks:X}-{info.Length:X}");
        }

        /// <summary>
        /// Load an extension assembly from a shadow copy to keep the original file unlocked.
        /// The assembly is loaded in place if the shadow copy cannot be created (e.g. no write permission on the folder).
        /// </summary>
        static Assembly LoadExtensionAssembly(string extensionPath)
        {
            string shadowPath = null;
            try
            {
                var shadowFolder = GetExtensionShadowFolder(extensionPath);
                shadowPath = Path.Combine(shadowFolder, Path.GetFileName(extensionPath));
                if (!File.Exists(shadowPath))
                {
                    Directory.CreateDirectory(shadowFolder);
                    //Copy to a temporary file then rename it: a process starting at the same time never loads a partial copy
                    var tempPath = shadowPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.Copy(extensionPath, tempPath);
                    try
                    {
                        File.Move(tempPath, shadowPath);
                    }
                    catch
                    {
                        //Copy already done by another process
                        File.Delete(tempPath);
                    }
                }
                return Assembly.LoadFrom(shadowPath);
            }
            catch (Exception ex)
            {
                Helper.WriteLogException($"Repository.LoadExtensionAssembly: shadow copy '{shadowPath}' not used", ex);
            }
            return Assembly.LoadFrom(extensionPath);
        }

        /// <summary>
        /// Delete the shadow copies of the previous versions of the extension assemblies (the ones still loaded by a running process are locked and kept)
        /// </summary>
        static void CleanExtensionShadowCopies(string extensionsFolder, string[] extensions)
        {
            try
            {
                var shadowRoot = Path.Combine(extensionsFolder, ExtensionsShadowFolderName);
                if (!Directory.Exists(shadowRoot)) return;

                var currentFolders = extensions.Select(i => GetExtensionShadowFolder(i)).ToList();
                foreach (var folder in Directory.GetDirectories(shadowRoot))
                {
                    if (currentFolders.Contains(folder, StringComparer.InvariantCultureIgnoreCase)) continue;
                    try
                    {
                        Directory.Delete(folder, true);
                    }
                    catch { }
                }
            }
            catch { }
        }

        /// <summary>
        /// Configuration files (*.scfx) of a folder in the alphabetical order of their names, whatever the operating system:
        /// Windows lists the files alphabetically, Linux in no defined order. The first matching source or device found in
        /// the lists (e.g. the audit source, the first source named 'Audit*') is then the same on every server.
        /// </summary>
        static string[] GetConfigurationFiles(string folder)
        {
            return Directory.GetFiles(folder, "*." + SealConfigurationFileExtension)
                .OrderBy(i => Path.GetFileName(i), StringComparer.OrdinalIgnoreCase).ToArray();
        }

        /// <summary>
        /// True if the configuration or security file has been modified
        /// </summary>
        public bool MustReload()
        {
            if (Configuration.FilePath != null && File.GetLastWriteTime(Configuration.FilePath) != Configuration.LastModification) return true;
            if (Security.FilePath != null && File.GetLastWriteTime(Security.FilePath) != Security.LastModification) return true;
            foreach (var item in Sources) if (File.GetLastWriteTime(item.FilePath) != item.LastModification) return true;
            foreach (var item in Devices.Where(i => i is OutputEmailDevice)) if (item.FilePath != null && File.GetLastWriteTime(item.FilePath) != ((OutputEmailDevice)item).LastModification) return true;
            //Check for new files
            foreach (var file in Directory.GetFiles(SourcesFolder, "*." + SealConfigurationFileExtension))
            {
                if (!Sources.Exists(i => i.FilePath == file)) return true;
            }
            foreach (var file in Directory.GetFiles(DevicesEmailFolder, "*." + SealConfigurationFileExtension))
            {
                if (!Devices.Exists(i => i.FilePath == file)) return true;
            }
            foreach (var file in Directory.GetFiles(DevicesFileServerFolder, "*." + SealConfigurationFileExtension))
            {
                if (!Devices.Exists(i => i.FilePath == file)) return true;
            }
            foreach (var file in Directory.GetFiles(DevicesSharePointFolder, "*." + SealConfigurationFileExtension))
            {
                if (!Devices.Exists(i => i.FilePath == file)) return true;
            }

            return false;
        }

        /// <summary>
        /// Check repository folders and create them if necessary
        /// </summary>
        public void CheckFolders()
        {
            try
            {
                if (!Directory.Exists(ViewsFolder)) Directory.CreateDirectory(ViewsFolder);
                if (!Directory.Exists(SourcesFolder)) Directory.CreateDirectory(SourcesFolder);
                if (!Directory.Exists(DevicesFolder)) Directory.CreateDirectory(DevicesFolder);
                if (!Directory.Exists(DevicesEmailFolder)) Directory.CreateDirectory(DevicesEmailFolder);
                if (!Directory.Exists(DevicesFileServerFolder)) Directory.CreateDirectory(DevicesFileServerFolder);
                if (!Directory.Exists(DevicesSharePointFolder)) Directory.CreateDirectory(DevicesSharePointFolder);
                if (!Directory.Exists(ReportsFolder)) Directory.CreateDirectory(ReportsFolder);
                if (!Directory.Exists(SettingsFolder)) Directory.CreateDirectory(SettingsFolder);
                if (!Directory.Exists(SecurityFolder)) Directory.CreateDirectory(SecurityFolder);
                if (!Directory.Exists(SecurityProvidersFolder)) Directory.CreateDirectory(SecurityProvidersFolder);
                if (!Directory.Exists(AssembliesFolder)) Directory.CreateDirectory(AssembliesFolder);
                if (!Directory.Exists(DynamicsFolder)) Directory.CreateDirectory(DynamicsFolder);
                if (!Directory.Exists(DynamicsNetFolder)) Directory.CreateDirectory(DynamicsNetFolder);
                if (!Directory.Exists(DynamicsWinFolder)) Directory.CreateDirectory(DynamicsWinFolder);
                if (!Directory.Exists(ExtensionsNetFolder)) Directory.CreateDirectory(ExtensionsNetFolder);
                if (!Directory.Exists(ExtensionsWinFolder)) Directory.CreateDirectory(ExtensionsWinFolder);
                if (!Directory.Exists(RazorCacheNetFolder)) Directory.CreateDirectory(RazorCacheNetFolder);
                if (!Directory.Exists(RazorCacheWinFolder)) Directory.CreateDirectory(RazorCacheWinFolder);
                if (!Directory.Exists(SubReportsFolder)) Directory.CreateDirectory(SubReportsFolder);
                if (!Directory.Exists(SpecialsFolder)) Directory.CreateDirectory(SpecialsFolder);
                if (!Directory.Exists(PersonalFolder)) Directory.CreateDirectory(PersonalFolder);
                if (!Directory.Exists(SchedulesFolder)) Directory.CreateDirectory(SchedulesFolder);
                if (!Directory.Exists(AIPromptsFolder)) Directory.CreateDirectory(AIPromptsFolder);
                if (!Directory.Exists(AISamplePromptsFolder)) Directory.CreateDirectory(AISamplePromptsFolder);
                if (!Directory.Exists(AIScriptsFolder)) Directory.CreateDirectory(AIScriptsFolder);
                if (!Directory.Exists(AISkillsFolder)) Directory.CreateDirectory(AISkillsFolder);
            }
            catch { }
        }

        /// <summary>
        /// Views folder
        /// </summary>
        public string ViewsFolder
        {
            get { return Path.Combine(RepositoryPath, "Views"); }
        }

        /// <summary>
        /// Sources folder
        /// </summary>
        public string SourcesFolder
        {
            get { return Path.Combine(RepositoryPath, "Sources"); }
        }

        /// <summary>
        /// Table templates folder
        /// </summary>
        public string TableTemplatesFolder
        {
            get { return Path.Combine(SourcesFolder, "TableTemplates"); }
        }

        /// <summary>
        /// Task templates folder
        /// </summary>
        public string TaskTemplatesFolder
        {
            get { return Path.Combine(SourcesFolder, "TaskTemplates"); }
        }

        /// <summary>
        /// Private Data Sources folder (and its sub-folders): Data Sources not loaded with the repository (e.g. one per customer).
        /// They are loaded on demand by the reports using them, and allowed to a user only if one of his security groups lists their GUID.
        /// </summary>
        public string PrivateSourcesFolder
        {
            get { return Path.Combine(SourcesFolder, "Private"); }
        }

        /// <summary>
        /// Private Data Source file found in the private folder
        /// </summary>
        public class PrivateSourceFile
        {
            /// <summary>GUID of the Data Source</summary>
            public string GUID;
            /// <summary>Name of the Data Source</summary>
            public string Name;
            /// <summary>Path of the file</summary>
            public string FilePath;
            /// <summary>Last write time of the file</summary>
            public DateTime LastWrite;
            /// <summary>Data Source loaded from the file, shared by the repositories that copy it</summary>
            internal MetaSource Master;
        }

        //Private Data Source files by path, shared by all the repositories
        static readonly Dictionary<string, PrivateSourceFile> _privateSourceFiles = new Dictionary<string, PrivateSourceFile>(StringComparer.OrdinalIgnoreCase);
        static DateTime _privateSourceScan = DateTime.MinValue;
        static string _privateSourceScanFolder = null;
        //Private Data Sources of this repository: copies of the master sources, with their references loaded from this repository
        readonly Dictionary<string, MetaSource> _privateSources = new Dictionary<string, MetaSource>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Returns the Private Data Source files found in the private folder and its sub-folders (the folder is scanned again at most every second)
        /// </summary>
        public List<PrivateSourceFile> GetPrivateSourceFiles()
        {
            lock (_privateSourceFiles)
            {
                var folder = PrivateSourcesFolder;
                if (_privateSourceScanFolder != folder || (DateTime.Now - _privateSourceScan).TotalSeconds >= 1)
                {
                    if (_privateSourceScanFolder != folder) _privateSourceFiles.Clear();
                    _privateSourceScanFolder = folder;
                    _privateSourceScan = DateTime.Now;
                    var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*." + SealConfigurationFileExtension, SearchOption.AllDirectories) : new string[0];
                    foreach (var path in _privateSourceFiles.Keys.Where(i => !files.Contains(i, StringComparer.OrdinalIgnoreCase)).ToList()) _privateSourceFiles.Remove(path);
                    foreach (var path in files)
                    {
                        var lastWrite = File.GetLastWriteTime(path);
                        if (_privateSourceFiles.TryGetValue(path, out var file) && file.LastWrite == lastWrite) continue;
                        try
                        {
                            //Only the GUID and the name are read, the source is loaded when it is used
                            file = new PrivateSourceFile() { FilePath = path, LastWrite = lastWrite };
                            using (var reader = XmlReader.Create(path))
                            {
                                reader.MoveToContent();
                                reader.ReadStartElement();
                                while (!reader.EOF && (file.GUID == null || file.Name == null))
                                {
                                    if (reader.NodeType == XmlNodeType.Element)
                                    {
                                        if (reader.Name == "GUID") file.GUID = reader.ReadElementContentAsString();
                                        else if (reader.Name == "Name") file.Name = reader.ReadElementContentAsString();
                                        else reader.Skip();
                                    }
                                    else if (reader.NodeType == XmlNodeType.EndElement) break;
                                    else reader.Read();
                                }
                            }
                            if (string.IsNullOrEmpty(file.Name)) file.Name = Path.GetFileNameWithoutExtension(path);
                            if (!string.IsNullOrEmpty(file.GUID)) _privateSourceFiles[path] = file;
                        }
                        catch (Exception ex)
                        {
                            Helper.WriteLogException("Repository.GetPrivateSourceFiles: " + path, ex);
                        }
                    }
                }
                return _privateSourceFiles.Values.ToList();
            }
        }

        /// <summary>
        /// Returns the Private Data Source having the given GUID, or null if there is no file for it in the private folder.
        /// The source is a copy of the file loaded once (reloaded when the file changes), its Data Source References are loaded from this repository.
        /// </summary>
        public MetaSource GetPrivateSource(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            var file = GetPrivateSourceFiles().FirstOrDefault(i => i.GUID == guid);
            if (file == null) return null;

            MetaSource master;
            lock (file)
            {
                if (file.Master == null)
                {
                    master = MetaSource.LoadFromFile(file.FilePath);
                    //Objects attached to the source (e.g. the default format of a column uses Source.Repository during the copy)
                    master.InitReferences(this);
                    file.Master = master;
                }
                master = file.Master;
            }
            lock (_privateSources)
            {
                if (_privateSources.TryGetValue(guid, out var current) && current.FilePath == master.FilePath && current.LastModification == master.LastModification) return current;

                var result = master.CloneOwnObjects();
                result.IsPrivate = true;
                //Added before the references are loaded: a private source referencing another one finds it
                _privateSources[guid] = result;
                result.InitReferences(this);
                return result;
            }
        }

        /// <summary>
        /// Returns the Data Source having the given GUID: a source of the repository or a Private Data Source
        /// </summary>
        public MetaSource FindSource(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            return Sources.FirstOrDefault(i => i.GUID == guid) ?? GetPrivateSource(guid);
        }

        /// <summary>
        /// Devices folder
        /// </summary>
        public string DevicesFolder
        {
            get { return Path.Combine(RepositoryPath, "Devices"); }
        }

        /// <summary>
        /// Devices Email folder
        /// </summary>
        public string DevicesEmailFolder
        {
            get { return Path.Combine(RepositoryPath, string.Format("Devices{0}Email", Path.DirectorySeparatorChar)); }
        }

        /// <summary>
        /// Devices File Server folder
        /// </summary>
        public string DevicesFileServerFolder
        {
            get { return Path.Combine(RepositoryPath, string.Format("Devices{0}FileServer", Path.DirectorySeparatorChar)); }
        }

        /// <summary>
        /// Devices SharePoint folder
        /// </summary>
        public string DevicesSharePointFolder
        {
            get { return Path.Combine(RepositoryPath, string.Format("Devices{0}SharePoint", Path.DirectorySeparatorChar)); }
        }

        /// <summary>
        /// Settings folder
        /// </summary>
        public string SettingsFolder
        {
            get { return Path.Combine(RepositoryPath, "Settings"); }
        }

        /// <summary>
        /// Full path of the Web Help Link when it names an existing file of the repository (e.g. 'Settings\Help.pdf'), null otherwise (URL or no link).
        /// </summary>
        public string WebHelpFilePath
        {
            get
            {
                var link = Configuration.WebHelpLink;
                if (string.IsNullOrWhiteSpace(link) || link.Contains("://")) return null;
                try
                {
                    var root = Path.GetFullPath(RepositoryPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    var path = Path.GetFullPath(Path.Combine(root, FileHelper.ConvertOSFilePath(link.Trim().TrimStart('\\', '/'))));
                    //The file must stay inside the repository
                    if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
                    return path;
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// Folder for AI system prompt files (Settings\AI\Prompts).
        /// </summary>
        public string AIPromptsFolder
        {
            get { return Path.Combine(SettingsFolder, "AI", "Prompts"); }
        }

        /// <summary>
        /// Folder for AI sample prompts files (Settings\AI\Prompts\Samples).
        /// </summary>
        public string AISamplePromptsFolder
        {
            get { return Path.Combine(SettingsFolder, "AI", "Samples"); }
        }

        /// <summary>
        /// Folder for AI tool execution script files (Settings\AI\Scripts).
        /// </summary>
        public string AIScriptsFolder
        {
            get { return Path.Combine(SettingsFolder, "AI", "Scripts"); }
        }

        /// <summary>
        /// Folder for AI skill instruction files (Settings\AI\Skills).
        /// </summary>
        public string AISkillsFolder
        {
            get { return Path.Combine(SettingsFolder, "AI", "Skills"); }
        }

        /// <summary>
        /// Security folder
        /// </summary>
        public string SecurityFolder
        {
            get { return Path.Combine(RepositoryPath, "Security"); }
        }

        /// <summary>
        /// Security Providers folder
        /// </summary>
        public string SecurityProvidersFolder
        {
            get { return Path.Combine(SecurityFolder, "Providers"); }
        }

        /// <summary>
        /// Reports folder
        /// </summary>
        public string ReportsFolder
        {
            get { return Path.Combine(RepositoryPath, "Reports"); }
        }

        /// <summary>
        /// Logs folder
        /// </summary>
        public string LogsFolder
        {
            get { return Path.Combine(RepositoryPath, "Logs"); }
        }

        /// <summary>
        /// View Images folder
        /// </summary>
        public string ViewImagesFolder
        {
            get { return Path.Combine(ViewsFolder, "img"); }
        }

        /// <summary>
        /// View Scripts folder (first-party application scripts; third-party libraries live under the 'lib' folder)
        /// </summary>
        public string ViewScriptsFolder
        {
            get { return Path.Combine(ViewsFolder, "js"); }
        }

        /// <summary>
        /// View Content folder (first-party application style sheets; third-party libraries live under the 'lib' folder)
        /// </summary>
        public string ViewContentFolder
        {
            get { return Path.Combine(ViewsFolder, "css"); }
        }

        /// <summary>
        /// Assemblies folder
        /// </summary>
        public string AssembliesFolder
        {
            get
            {
                return Path.Combine(RepositoryPath, "Assemblies");
            }
        }

        /// <summary>
        /// Dynamic assemblies folder: holds the source .cs files (shared by all runtimes). Compiled assemblies go to the Net/Win sub-folders.
        /// </summary>
        public string DynamicsFolder
        {
            get
            {
                return Path.Combine(AssembliesFolder, "Dynamics");
            }
        }

        /// <summary>
        /// Dynamic assemblies folder for the .NET (non-Windows) runtime: holds the compiled assemblies.
        /// </summary>
        public string DynamicsNetFolder
        {
            get
            {
                return Path.Combine(AssembliesFolder, "Dynamics", "Net");
            }
        }

        /// <summary>
        /// Dynamic assemblies folder for Windows applications: holds the compiled assemblies.
        /// </summary>
        public string DynamicsWinFolder
        {
            get
            {
                return Path.Combine(AssembliesFolder, "Dynamics", "Win");
            }
        }

        /// <summary>
        /// Extension assemblies built against SealLibrary (Web Server, .NET runtime), loaded at the repository initialization.
        /// </summary>
        public string ExtensionsNetFolder
        {
            get
            {
                return Path.Combine(AssembliesFolder, "Extensions", "Net");
            }
        }

        /// <summary>
        /// Extension assemblies built against SealLibraryWin (Windows applications), loaded at the repository initialization.
        /// </summary>
        public string ExtensionsWinFolder
        {
            get
            {
                return Path.Combine(AssembliesFolder, "Extensions", "Win");
            }
        }

        /// <summary>
        /// Razor cache parent folder. Compiled assemblies are stored in the Net/Win sub-folders.
        /// </summary>
        public string RazorCacheFolder
        {
            get
            {
                return Path.Combine(AssembliesFolder, "RazorCache");
            }
        }

        /// <summary>
        /// Razor cache folder for compiled assemblies for the .NET (non-Windows) runtime.
        /// </summary>
        public string RazorCacheNetFolder
        {
            get
            {
                return Path.Combine(AssembliesFolder, "RazorCache", "Net");
            }
        }

        /// <summary>
        /// Razor cache folder for compiled assemblies for Windows applications.
        /// </summary>
        public string RazorCacheWinFolder
        {
            get
            {
                return Path.Combine(AssembliesFolder, "RazorCache", "Win");
            }
        }

        /// <summary>
        /// SubReports folder
        /// </summary>
        public string SubReportsFolder
        {
            get { return Path.Combine(RepositoryPath, "SubReports"); }
        }

        /// <summary>
        /// SpecialFolders folder
        /// </summary>
        public string SpecialsFolder
        {
            get { return Path.Combine(RepositoryPath, "SpecialFolders"); }
        }

        /// <summary>
        /// SpecialsFolder Personal folder
        /// </summary>
        public string PersonalFolder
        {
            get { return Path.Combine(SpecialsFolder, "Personal"); }
        }

        /// <summary>
        /// Name of the recycle bin sub-folder created in each user's personal folder.
        /// </summary>
        public const string RecycleBinFolderName = "BIN";

        /// <summary>
        /// Returns the recycle bin folder path for a user (PersonalFolder/{user}/BIN), creating it if needed
        /// </summary>
        public string GetRecycleBinFolder(SecurityUser user)
        {
            var bin = Path.Combine(GetPersonalFolder(user), RecycleBinFolderName);
            if (!Directory.Exists(bin)) Directory.CreateDirectory(bin);
            PurgeRecycleBin(bin);
            return bin;
        }

        /// <summary>
        /// Deletes recycle bin items older than Configuration.RecycleBinDays. Items are named '{yyyyMMddHHmmss}_{originalName}',
        /// so the deletion date is read from the file name prefix. If RecycleBinDays is 0, items are kept forever (no purge).
        /// </summary>
        public void PurgeRecycleBin(string binFolder)
        {
            try
            {
                int days = Configuration != null ? Configuration.RecycleBinDays : 0;
                if (days <= 0 || !Directory.Exists(binFolder)) return;

                var limit = DateTime.UtcNow.AddDays(-days);
                foreach (var file in Directory.GetFiles(binFolder))
                {
                    var name = Path.GetFileName(file);
                    //Prefix is the UTC deletion timestamp '{yyyyMMddHHmmss}_'; fall back to last write time if it cannot be parsed
                    DateTime deletedOn;
                    var prefix = name.Length >= 14 ? name.Substring(0, 14) : "";
                    if (!DateTime.TryParseExact(prefix, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out deletedOn))
                        deletedOn = File.GetLastWriteTimeUtc(file);

                    if (deletedOn < limit)
                    {
                        try { FileHelper.DeleteFile(file); }
                        catch { }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// SpecialsFolder Schedules folder
        /// </summary>
        public string SchedulesFolder
        {
            get { return Path.Combine(SpecialsFolder, "Schedules"); }
        }

        /// <summary>
        /// Name of the hidden sub-folder created in each user's personal folder to store his web schedules
        /// </summary>
        public const string WebSchedulesFolderName = "_Schedules";

        /// <summary>
        /// Returns the folder of the web schedules of a user (PersonalFolder/{user}/_Schedules), the folder is not created
        /// </summary>
        public string GetWebSchedulesFolder(SecurityUser user)
        {
            return Path.Combine(GetPersonalFolder(user), WebSchedulesFolderName);
        }

        /// <summary>
        /// Returns the web schedule files of all the users matching a search pattern
        /// </summary>
        public List<string> GetWebScheduleFiles(string searchPattern)
        {
            var result = new List<string>();
            if (!Directory.Exists(PersonalFolder)) return result;
            foreach (var folder in Directory.GetDirectories(PersonalFolder))
            {
                var schedulesFolder = Path.Combine(folder, WebSchedulesFolderName);
                if (Directory.Exists(schedulesFolder)) result.AddRange(Directory.GetFiles(schedulesFolder, searchPattern));
            }
            return result;
        }

        /// <summary>
        /// True if the name is a hidden system sub-folder of a personal folder (agent chat sessions, web schedules): never exposed in the Web Report Server
        /// </summary>
        public static bool IsPersonalSystemFolder(string name)
        {
            //Windows file names ignore the case: '_schedules' is the folder '_Schedules'
            return string.Equals(name, AgentFolders.FolderName, StringComparison.OrdinalIgnoreCase) || string.Equals(name, WebSchedulesFolderName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns the personal folder path of a user
        /// </summary>
        public string GetPersonalFolder(SecurityUser user)
        {
            var name = user.GetPersonalFolderName();
            if (Configuration.HostForPersonalFolder && !string.IsNullOrEmpty(user.WebHostName)) name = user.WebHostName + "_" + name;
            name = FileHelper.CleanFilePath(name, "_");
            if (string.IsNullOrEmpty(name)) name = "_";
            //A name made of dots and spaces ('.', '..') is not a folder name: it would be the root of the personal folders or the repository
            else if (name.Trim('.', ' ') == "") name = "_" + new string('_', name.Length);
            string result = Path.Combine(PersonalFolder, name);
            if (!Directory.Exists(result)) Directory.CreateDirectory(result);
            return result;
        }

        /// <summary>
        /// Returns the personal folder name of a user
        /// </summary>
        public string GetPersonalFolderName(SecurityUser user)
        {
            var name = user.GetPersonalFolderName();
            //No name (e.g. provider 'No Security'): 'Personal' alone
            if (string.IsNullOrEmpty(name) || name == "_") return TranslateWeb("Personal");
            return TranslateWeb("Personal") + string.Format(" ({0})", name);
        }

        string _notificationDeviceMissingGUID = null;

        /// <summary>
        /// Email device used for the notifications: the device chosen in the server configuration (Notification Email Device), else
        /// the first email device having 'Used for notification' set, else the first email device (devices loaded in the alphabetical
        /// order of their file names). A configured device that does not exist anymore is logged once and the default rule applies.
        /// </summary>
        public OutputEmailDevice NotificationEmailDevice
        {
            get
            {
                var devices = Devices.OfType<OutputEmailDevice>();
                var guid = Configuration.NotificationDeviceGUID;
                if (!string.IsNullOrEmpty(guid))
                {
                    var configured = devices.FirstOrDefault(i => i.GUID == guid);
                    if (configured != null) return configured;
                    if (_notificationDeviceMissingGUID != guid)
                    {
                        _notificationDeviceMissingGUID = guid;
                        Helper.WriteLogEntry("Seal Notification", EventLogEntryType.Warning, $"The Notification Email Device of the server configuration ({guid}) does not exist: the device having 'Used for notification' is used.");
                    }
                }
                return devices.FirstOrDefault(i => i.UsedForNotification) ?? devices.FirstOrDefault();
            }
        }

        /// <summary>
        /// Send an Email using the first Notification Email Device.
        /// </summary>

        public bool SendNotificationEmail(string from, string to, string subject, bool isHtmlBody, string body)
        {
            var device = NotificationEmailDevice;
            if (device == null) device = Devices.OfType<OutputEmailDevice>().FirstOrDefault();
            if (device == null)
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Error, "No email device is defined in the repository to send notifications. Please use the Server Manager application to define at least an Email Device.");
            }
            else
            {
                try
                {
                    device.SendEmail(from, to, subject, isHtmlBody, body);
                    return true;
                }
                catch (Exception emailEx)
                {
                    Helper.WriteLogEntryScheduler(EventLogEntryType.Error, string.Format("Try 1: Error got trying sending notification email using device '{0}'.\r\n{1}", device.FullName, emailEx.Message + (emailEx.InnerException != null ? "\r\n" + emailEx.InnerException.Message : "")));
                    try
                    {
                        if (body.Length > 10000) body = body.Substring(1, 10000); //Body is perhaps too big
                        device.SendEmail(from, to, subject, isHtmlBody, body);
                        return true;
                    }
                    catch (Exception emailEx2)
                    {
                        Helper.WriteLogEntryScheduler(EventLogEntryType.Error, string.Format("Try 2: Error got trying sending notification email using device '{0}'.\r\n{1}", device.FullName, emailEx2.Message + (emailEx2.InnerException != null ? "\r\n" + emailEx2.InnerException.Message : "")));
                    }
                }
            }
            return false;
        }
        /// <summary>
        /// Translations file name pattern
        /// </summary>
        public string TranslationsPattern
        {
            get { return "Translations*.csv"; }
        }

        /// <summary>
        /// Translations file name pattern
        /// </summary>
        public string TranslationsExcelPattern
        {
            get { return "Translations*.xlsx"; }
        }

        /// <summary>
        /// Repository translations file name
        /// </summary>
        public string RepositoryTranslationsPath
        {
            get { return Path.Combine(SettingsFolder, "RepositoryTranslations.csv"); }
        }

        /// <summary>
        /// Configuration file path
        /// </summary>
        public string ConfigurationPath
        {
            get { return Path.Combine(SettingsFolder, "Configuration.xml"); }
        }

        /// <summary>
        /// AI Configuration file path
        /// </summary>
        public string AIConfigurationPath
        {
            get { return Path.Combine(SettingsFolder, "AI", "AIConfiguration.xml"); }
        }

        /// <summary>
        /// Security file path
        /// </summary>
        public string SecurityPath
        {
            get { return Path.Combine(SecurityFolder, "Security.xml"); }
        }

        /// <summary>
        /// Replace the repository keywords in a string
        /// </summary>
        public string ReplaceRepositoryKeyword(string inputFolder)
        {
            return ReplaceRepositoryKeyword(inputFolder, 0);
        }

        //Maximum depth of variables referencing other variables (protects against a variable referencing itself)
        const int MaxVariableDepth = 10;

        string ReplaceRepositoryKeyword(string inputFolder, int depth)
        {
            if (string.IsNullOrEmpty(inputFolder)) return "";
            var result = inputFolder;
            if (depth < MaxVariableDepth && result.Contains(SealVariableKeywordPrefix, StringComparison.OrdinalIgnoreCase))
            {
                //%VAR:Name% replaced by the value of the variable, kept as is if the variable is not defined
                result = System.Text.RegularExpressions.Regex.Replace(result, "%VAR:([^%]+)%", m => GetVariable(m.Groups[1].Value, null, depth + 1) ?? m.Value, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            return result.Replace(Repository.SealRepositoryKeyword, RepositoryPath).Replace(SealPersonalRepositoryKeyword, PersonalFolder).Replace(SealReportsRepositoryKeyword, ReportsFolder);
        }

        /// <summary>
        /// Value of a variable defined in the server configuration (name case-insensitive), or defaultValue if the variable is not defined.
        /// The keywords of the repository (e.g. %SEALREPOSITORY%), the other variables (%VAR:Name%) and the environment variables (e.g. %USERPROFILE%) are replaced in the value.
        /// </summary>
        public string GetVariable(string name, string defaultValue = null)
        {
            return GetVariable(name, defaultValue, 0);
        }

        string GetVariable(string name, string defaultValue, int depth)
        {
            var value = Configuration?.GetVariableRawValue(name);
            if (value == null) return defaultValue;
            return ReplaceRepositoryKeyword(Environment.ExpandEnvironmentVariables(value), depth);
        }

        /// <summary>
        /// Path of a report as written in the audit, without the location of the repository: relative to the Reports folder (same as the Web Report Server path),
        /// else relative to the repository, else the file name for a file outside of the repository
        /// </summary>
        public string GetAuditPath(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return filePath;
            var reportsFolder = ReportsFolder.TrimEnd(Path.DirectorySeparatorChar);
            if (filePath.StartsWith(reportsFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return filePath.Substring(reportsFolder.Length);
            var repositoryFolder = RepositoryPath.TrimEnd(Path.DirectorySeparatorChar);
            if (filePath.StartsWith(repositoryFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return filePath.Substring(repositoryFolder.Length);
            return Path.GetFileName(filePath);
        }

        /// <summary>
        /// All report formats available
        /// </summary>
        public List<ReportFormat> ResultAllFormats
        {
            get
            {
                var result = new List<ReportFormat>();
                foreach (ReportFormat format in Enum.GetValues(typeof(ReportFormat)))
                {
                    result.Add(format);
                }
                return result;
            }
        }

        /// <summary>
        /// Result report formats allowed by the configuration
        /// </summary>
        public List<ReportFormat> ResultAllowedFormats
        {
            get
            {
                if (Configuration.ReportFormats.Count == 0) return ResultAllFormats;
                return (from f in Configuration.ReportFormats select (ReportFormat)Enum.Parse(typeof(ReportFormat), f)).ToList();
            }
        }

        #region Translations and Cultures

        //Translations, one dictionary per context
        Dictionary<string, RepositoryTranslation> _translations = null;

        /// <summary>
        /// Current translations
        /// </summary>
        public Dictionary<string, RepositoryTranslation> Translations
        {
            get
            {
                if (_translations == null)
                {
                    lock (this)
                    {
                        _translations = new Dictionary<string, RepositoryTranslation>();
                        foreach (string path in Directory.GetFiles(SettingsFolder, TranslationsPattern))
                        {
                            var excelPath = Path.ChangeExtension(path, "xlsx");
                            if (!File.Exists(excelPath)) RepositoryTranslation.InitFromCSV(_translations, path, false);
                        }
                        //Translations.xlsx (standard, replaced by each installation or patch) first, then the other Translations*.xlsx files
                        //in the order of their names (e.g. Translations.Custom.xlsx): they override the standard texts,
                        //an empty cell keeps the text loaded before
                        var excelPaths = Directory.GetFiles(SettingsFolder, TranslationsExcelPattern)
                            .OrderBy(i => string.Equals(Path.GetFileName(i), "Translations.xlsx", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                            .ThenBy(i => Path.GetFileName(i), StringComparer.OrdinalIgnoreCase);
                        foreach (string path in excelPaths)
                        {
                            var isStandard = string.Equals(Path.GetFileName(path), "Translations.xlsx", StringComparison.OrdinalIgnoreCase);
                            RepositoryTranslation.InitFromExcel(_translations, path, false, !isStandard);
                        }
                    }
                }
                return _translations;
            }
        }

        Dictionary<string, string> _jsTranslations = null;
        /// <summary>
        /// Current JavaScript translations
        /// </summary>
        public Dictionary<string, string> JSTranslations
        {
            get
            {
                if (_jsTranslations == null)
                {
                    lock (this)
                    {
                        _jsTranslations = new Dictionary<string, string>();
                        foreach (var translation in Translations.Values.Where(i => i.Context == "WebJS"))
                        {
                            var value = translation.Reference;
                            if (translation.Translations.ContainsKey(CultureInfo.TwoLetterISOLanguageName))
                            {
                                value = translation.Translations[CultureInfo.TwoLetterISOLanguageName];
                                if (string.IsNullOrEmpty(value)) value = translation.Reference;
                            }
                            if (!_jsTranslations.ContainsKey(translation.Reference)) _jsTranslations.Add(translation.Reference, value);
                        }
                    }
                }
                return _jsTranslations;
            }
        }

        /// <summary>
        /// Returns the list of two-letter language codes available in the translation files
        /// </summary>
        public List<string> GetInstalledTranslationLanguages()
        {
            var result = new List<string>();
            if (Translations.Count > 0)
            {
                result = Translations.Values.First().Translations.Keys.ToList();
            }
            return result;
        }

        /// <summary>
        /// Translate a reference text in a context
        /// </summary>
        public string Translate(string context, string reference)
        {
            return Translate(CultureInfo.TwoLetterISOLanguageName, context, reference);
        }

        /// <summary>
        /// Translate a reference text in a Web context
        /// </summary>
        public string TranslateWeb(string reference)
        {
            return Translate(CultureInfo.TwoLetterISOLanguageName, "Web", reference);
        }

        /// <summary>
        /// Translate a reference text in a WebJS context
        /// </summary>
        public string TranslateWebJS(string reference)
        {
            return Translate(CultureInfo.TwoLetterISOLanguageName, "WebJS", reference);
        }

        /// <summary>
        /// Translate a reference text in a Report context
        /// </summary>
        public string TranslateReport(string reference)
        {
            return Translate(CultureInfo.TwoLetterISOLanguageName, "Report", reference);
        }

        /// <summary>
        /// Translate a reference text in a Report context for JavaScript use
        /// </summary>
        public string TranslateReportToJS(string reference)
        {
            return Helper.ToJS(Translate(CultureInfo.TwoLetterISOLanguageName, "Report", reference));
        }

        Dictionary<string, RepositoryTranslation> _repositoryWildCharTranslations = null;

        Dictionary<string, RepositoryTranslation> _repositoryTranslations = null;
        volatile bool _repositoryTranslationsLoaded = false;
        readonly object _repositoryTranslationsLock = new object();
        /// <summary>
        /// Current repository translations
        /// </summary>
        public Dictionary<string, RepositoryTranslation> RepositoryTranslations
        {
            get
            {
                if (!_repositoryTranslationsLoaded)
                {
                    //Other threads wait here until the translations are fully loaded
                    lock (_repositoryTranslationsLock)
                    {
                        //If the dictionary is already set, the getter is re-entered by the translations script of the loading thread
                        if (!_repositoryTranslationsLoaded && _repositoryTranslations == null)
                        {
                            try
                            {
                                var translations = new Dictionary<string, RepositoryTranslation>();
                                var excelPath = Path.ChangeExtension(RepositoryTranslationsPath, "xlsx");
                                if (File.Exists(excelPath)) RepositoryTranslation.InitFromExcel(translations, excelPath, true);
                                else RepositoryTranslation.InitFromCSV(translations, RepositoryTranslationsPath, true);
                                _repositoryTranslations = translations;

                                //Execute script if any
                                if (!string.IsNullOrEmpty(Configuration.RepositoryTranslationsScript))
                                {
                                    RazorHelper.CompileExecute(Configuration.RepositoryTranslationsScript, this);
                                }
                            }
                            finally
                            {
                                if (_repositoryTranslations == null) _repositoryTranslations = new Dictionary<string, RepositoryTranslation>();
                                _repositoryTranslationsLoaded = true;
                            }
                        }
                    }
                }
                return _repositoryTranslations;
            }
        }

        /// <summary>
        /// Load repository translations from a data table having columns: Context,Instance,Reference,en,fr,etc.
        /// </summary>
        public void LoadRepositoryTranslationsFromDataTable(DataTable dt)
        {
            RepositoryTranslation.InitFromDataTable(RepositoryTranslations, dt, true);
        }

        /// <summary>
        /// Force reload of repository translations
        /// </summary>
        public void ReloadRepositoryTranslations()
        {
            lock (_repositoryTranslationsLock)
            {
                _repositoryTranslations = null;
                _repositoryWildCharTranslations = null;
                _repositoryTranslationsLoaded = false;
            }
        }

        /// <summary>
        /// Find a repository translation from a culture, context, instance and reference
        /// </summary>
        public RepositoryTranslation FindRepositoryTranslation(string context, string instance, string reference)
        {
            RepositoryTranslation result = null;
            if (string.IsNullOrEmpty(reference)) return null;

            try
            {
                var key = context + "\r" + reference + "\r" + instance;
                result = RepositoryTranslations.ContainsKey(key) ? RepositoryTranslations[key] : null;
                if (result == null)
                {
                    //Wild char management
                    //The dictionary is filled before being published: another thread must never enumerate it while it is built
                    var wildCharTranslations = _repositoryWildCharTranslations;
                    if (wildCharTranslations == null)
                    {
                        wildCharTranslations = new Dictionary<string, RepositoryTranslation>();
                        foreach (var k in RepositoryTranslations.Keys.Where(i => i.Contains('*')))
                        {
                            wildCharTranslations.Add(k, RepositoryTranslations[k]);
                        }
                        _repositoryWildCharTranslations = wildCharTranslations;
                    }

                    foreach (var t in wildCharTranslations.Values.Where(i => i.Context == context && i.Reference == reference))
                    {
                        if (Helper.IsMatchWildcard(instance, t.Instance))
                        {
                            result = t;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("FindTranslation", ex);
            }
            return result;
        }

        /// <summary>
        /// Translate a reference text in a repository context
        /// </summary>
        public string RepositoryTranslate(string culture, string context, string instance, string reference)
        {
            string result = null;
            try
            {
                RepositoryTranslation myTranslation = FindRepositoryTranslation(context, instance, reference);
                if (!string.IsNullOrEmpty(culture) && myTranslation != null)
                {
                    if (myTranslation.Translations.ContainsKey(culture))
                    {
                        result = myTranslation.Translations[culture];
                    }
                }
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("RepositoryTranslate", ex);
            }
            if (string.IsNullOrEmpty(result)) result = reference;
            if (string.IsNullOrEmpty(result)) result = "";
            return result;
        }

        /// <summary>
        /// Translate a reference text in a repository context with the current culture
        /// </summary>
        public string RepositoryTranslate(string context, string instance, string reference)
        {
            return RepositoryTranslate(CultureInfo.TwoLetterISOLanguageName, context, instance, reference);
        }

        /// <summary>
        /// Translate a progress label of the AI agents (text shown while a tool runs or a skill loads).
        /// A translation of the repository (RepositoryTranslations, context 'AIToolProgress') is used first,
        /// then the translation of the product (Translations.xlsx, context 'AIToolProgress'): the labels of the
        /// built-in tools are translated even when the repository has its own repository translations.
        /// </summary>
        public string TranslateAIProgress(string culture, string reference)
        {
            if (string.IsNullOrEmpty(culture)) culture = CultureInfo.TwoLetterISOLanguageName;
            var result = RepositoryTranslate(culture, "AIToolProgress", "*", reference);
            if (result != reference) return result;
            return Translate(culture, "AIToolProgress", reference);
        }

        /// <summary>
        /// Translate an Element
        /// </summary>
        public string TranslateColumn(MetaColumn col)
        {
            return RepositoryTranslate("Element", col.Category + '.' + col.DisplayName, col.DisplayName);
        }

        /// <summary>
        /// Translate the description of a Column (semantic layer)
        /// </summary>
        public string TranslateColumnDescription(MetaColumn col)
        {
            return RepositoryTranslate("ElementDescription", col.Category + '.' + col.DisplayName, col.Description);
        }

        /// <summary>
        /// Translate the description of a Table (semantic layer)
        /// </summary>
        public string TranslateTableDescription(MetaTable table)
        {
            return RepositoryTranslate("TableDescription", table.AliasName, table.Description);
        }

        /// <summary>
        /// Translate the description of a Join (semantic layer)
        /// </summary>
        public string TranslateJoinDescription(MetaJoin join)
        {
            return RepositoryTranslate("JoinDescription", join.Name, join.Description);
        }

        /// <summary>
        /// Translate the description of an Enumerated list (semantic layer)
        /// </summary>
        public string TranslateEnumDescription(MetaEnum instance)
        {
            return RepositoryTranslate("EnumDescription", instance.Name, instance.Description);
        }

        /// <summary>
        /// Translate the description of a Connection (semantic layer)
        /// </summary>
        public string TranslateConnectionDescription(MetaConnection connection)
        {
            return RepositoryTranslate("ConnectionDescription", connection.Source.Name + '.' + connection.Name, connection.Description);
        }

        /// <summary>
        /// Translate a Category
        /// </summary>
        public string TranslateCategory(string instance, string reference)
        {
            return RepositoryTranslate("Category", instance, reference);
        }

        /// <summary>
        /// Translate a full category path
        /// </summary>
        public string TranslateCategoryPath(string instance)
        {
            string result = "", current = "";
            string[] categories = instance.Split('/');
            foreach (var category in categories)
            {
                current += (!string.IsNullOrEmpty(current) ? "/" : "") + category;
                result += (!string.IsNullOrEmpty(result) ? "/" : "") + TranslateCategory(current, category);
            }
            return result;
        }

        /// <summary>
        /// Translate a Device
        /// </summary>
        public string TranslateDevice(string instance, string reference)
        {
            return RepositoryTranslate("Device", instance, reference);
        }

        /// <summary>
        /// Translate a Connection
        /// </summary>
        public string TranslateConnection(MetaConnection connection)
        {
            return RepositoryTranslate("Connection", connection.Source.Name + '.' + connection.Name, connection.Name);
        }

        /// <summary>
        /// Translate a full Folder Path
        /// </summary>
        public string TranslateFolderPath(string path)
        {
            if (path == Path.DirectorySeparatorChar.ToString()) return path;

            string path2 = path;
            string result = "";
            while (!string.IsNullOrEmpty(path2) && path2 != Path.DirectorySeparatorChar.ToString())
            {
                result = Path.DirectorySeparatorChar.ToString() + TranslateFolderName(path2) + result;
                path2 = Path.GetDirectoryName(path2);
            }
            return result;
        }

        /// <summary>
        /// Translate a folder name
        /// </summary>
        public string TranslateFolderName(string path)
        {
            return RepositoryTranslate("FolderName", path.StartsWith(ReportsFolder) ? path.Substring(ReportsFolder.Length) : path, Path.GetFileName(FileHelper.ConvertOSFilePath(path)));
        }

        /// <summary>
        /// Translate a file name
        /// </summary>
        public string TranslateFileName(string path)
        {
            return RepositoryTranslate("FileName", path.StartsWith(ReportsFolder) ? path.Substring(ReportsFolder.Length) : path, Path.GetFileNameWithoutExtension(FileHelper.ConvertOSFilePath(path)));
        }

        /// <summary>
        /// Translate a report display name
        /// </summary>
        public string TranslateReportDisplayName(string instance, string name)
        {
            return RepositoryTranslate("ReportDisplayName", instance, name);
        }

#if DEBUG
        /// <summary>
        /// List of translations requested but not found (Debug builds only)
        /// </summary>
        static public List<RepositoryTranslation> UnkownTranslations = new List<RepositoryTranslation>();

        /// <summary>
        /// Debug helper to trace unknown translations and translation usage (Debug builds only)
        /// </summary>
        public void FlushTranslationUsage()
        {
            /*
            if (Translations.Count > 0)
            {
                if (UnkownTranslations.Count > 0)
                {
                    Debug.WriteLine("\r\nUnknown translations, you should complete the Translations.csv file with:");
                    string context = "";
                    foreach (var translation in UnkownTranslations.OrderBy(i => i.Context))
                    {
                        if (context != translation.Context)
                        {
                            context = translation.Context;
                            Debug.WriteLine(string.Format("For Context -> {0}", translation.Context));
                        }
                        Debug.WriteLine(string.Format("{0}", translation.Reference));
                    }
                }
                Debug.WriteLine("\r\nTranslations usage: consider to remove translations not used from the Translations.csv file:");
                foreach (var translation in Translations.Values.OrderBy(i => i.Usage)) Debug.WriteLine(string.Format("Used {0} time(s): (Context:{1}) {2}", translation.Usage, translation.Context, translation.Reference));
            }*/
        }
#endif

        /// <summary>
        /// Translate a reference text
        /// </summary>
        public string Translate(string culture, string context, string reference)
        {
            string result = reference;
            try
            {
                var key = context + "\r" + reference;
                RepositoryTranslation myTranslation = Translations.ContainsKey(key) ? Translations[key] : null;
                if (myTranslation != null)
                {
#if DEBUG
                    myTranslation.Usage++;
#endif
                    if (!string.IsNullOrEmpty(culture) && myTranslation.Translations.ContainsKey(culture))
                    {
                        result = myTranslation.Translations[culture];
                        if (string.IsNullOrEmpty(result)) result = reference;
                    }
                }
                else
                {
#if DEBUG
                    if (!UnkownTranslations.Exists(i => i.Context == context && i.Reference == reference)) UnkownTranslations.Add(new RepositoryTranslation() { Context = context, Reference = reference });
#endif
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex.Message);
            }
            return result;
        }

        #endregion

        #region Encryption keys

        /// <summary>
        /// Decrypt a value using the key name and the encryption mode
        /// </summary>
        public string DecryptValue(string value, string keyName, bool useAES = false)
        {
            return Configuration.DecryptValue(value, keyName, useAES);
        }

        /// <summary>
        /// Encrypt a value using the key name and the encryption mode
        /// </summary>
        public string EncryptValue(string value, string keyName, bool useAES = false)
        {
            return Configuration.EncryptValue(value, keyName, useAES);
        }

        /// <summary>
        /// Get an application key or password
        /// </summary>
        public string GetApplicationKey(string keyName)
        {
            return Configuration.GetApplicationKey(keyName);
        }

        #endregion

        #region Helpers
        //Helpers
        /// <summary>
        /// Find and load report form its identifier
        /// </summary>
        public Report FindReport(string folder, string GUID)
        {
            Report result = null;
            foreach (string reportPath in Directory.GetFiles(folder, "*." + SealReportFileExtension))
            {
                try
                {
                    Report report = Report.LoadFromFile(reportPath, this);
                    if (report.GUID == GUID)
                    {
                        result = report;
                        break;
                    }
                }
                catch { }
            }

            if (result == null)
            {
                foreach (string subFolder in Directory.GetDirectories(folder))
                {
                    Report report = FindReport(subFolder, GUID);
                    if (report != null)
                    {
                        result = report;
                        break;
                    }
                }
            }

            return result;
        }


        #endregion
    }
}
