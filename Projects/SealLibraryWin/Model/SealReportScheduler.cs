//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Seal.Helpers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace Seal.Model
{
    /// <summary>
    /// Main Scheduler to execute the report schedules defined in a repository.
    /// </summary>
    public class SealReportScheduler
    {
        Dictionary<string, SealSchedule> _schedules = null;

        /// <summary>
        /// Loads a schedule from its identifier, returns null if the schedule file does not exist
        /// </summary>
        public static SealSchedule LoadSealSchedule(string scheduleGUID)
        {
            foreach (var file in getScheduleFiles($"*{scheduleGUID}.xml"))
            {
                return loadSealSchedule(file);
            }
            return null;
        }

        /// <summary>
        /// Schedule files of the repository and web schedule files of the personal folders
        /// </summary>
        static List<string> getScheduleFiles(string searchPattern)
        {
            var result = Directory.GetFiles(Repository.Instance.SchedulesFolder, searchPattern).ToList();
            result.AddRange(Repository.Instance.GetWebScheduleFiles(searchPattern));
            return result;
        }

        static SealSchedule loadSealSchedule(string file)
        {
            var schedule = SealSchedule.LoadFromFile(file);
            //Adjust report path if necessary (case of copy between Windows OS to Linux OS)    
            if (!File.Exists(schedule.ReportPath))
            {
                var newReportPath = Repository.Instance.ReportsFolder + schedule.ReportPath;
                if (Path.DirectorySeparatorChar == '/' && newReportPath.Contains("\\")) newReportPath = newReportPath.Replace("\\", "/");
                else if (Path.DirectorySeparatorChar == '\\' && newReportPath.Contains("/")) newReportPath = newReportPath.Replace("/", "\\");
                if (File.Exists(newReportPath)) schedule.ReportPath = newReportPath;
            }
            return schedule;
        }

        void loadSchedules()
        {
            if (_schedules == null) _schedules = new Dictionary<string, SealSchedule>();
            lock (_schedules)
            {
                foreach (var file in getScheduleFiles("*.xml"))
                {
                    var schedule = _schedules.Values.FirstOrDefault(i => i.FilePath == file);
                    if (schedule == null || (!schedule.BeingExecuted && File.GetLastWriteTime(file) != schedule.LastModification))
                    {
                        try
                        {
                            schedule = loadSealSchedule(file);
                            if (_schedules.ContainsKey(schedule.GUID)) _schedules[schedule.GUID] = schedule;
                            else _schedules.Add(schedule.GUID, schedule);
                        }

                        catch (Exception ex)
                        {
                            Helper.WriteLogEntryScheduler(EventLogEntryType.Error, string.Format("Error loading '{0}'.\r\n{1}", file, ex.Message));
                        }
                    }
                }

                //Remove lost schedules
                foreach (var schedule in _schedules.Values.Where(i => !File.Exists(i.FilePath)).ToList())
                {
                    _schedules.Remove(schedule.GUID);
                }
            }
        }

        /// <summary>
        /// True if the scheduler is running
        /// </summary>
        public static bool Running = true;

        static SealReportScheduler _instance = null;
        /// <summary>
        /// A general static instance of the Scheduler.
        /// </summary>
        public static SealReportScheduler Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = new SealReportScheduler();
                }
                return _instance;
            }
        }

        /// <summary>
        /// Loads the report of a schedule, returns null if the report file does not exist
        /// </summary>
        public static Report GetScheduledReport(SealSchedule refSchedule)
        {
            Report report = null;
            var reportPath = refSchedule.ReportPath;
            if (!File.Exists(reportPath)) reportPath = Repository.Instance.ReportsFolder + reportPath;

            if (File.Exists(reportPath) && FileHelper.IsReportFile(reportPath)) report = Report.LoadFromFile(reportPath, Repository.Instance);

            if (report == null || report.GUID != refSchedule.ReportGUID)
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, string.Format("The report of schedule '{0}' does not exists ('{1}').\r\nSearching for the report in the repository...", refSchedule.FilePath, refSchedule.ReportPath));

                //Report has been moved or renamed: search report from its GUID in the report folder
                report = Repository.Instance.FindReport(Repository.Instance.ReportsFolder, refSchedule.ReportGUID);
                if (report != null)
                {
                    Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, string.Format("Report of schedule '{0}' has changed to '{1}'", refSchedule.FilePath, report.FilePath));
                }
            }

            //Web schedule: the output and the schedule are not in the report file
            if (report != null && refSchedule.IsWebSchedule) refSchedule.InjectWebSchedule(report);
            return report;
        }

        Report getScheduledReport(SealSchedule refSchedule)
        {
            Report report = GetScheduledReport(refSchedule);
            if (report == null && refSchedule.IsWebSchedule)
            {
                //A web schedule belongs to its owner: disabled but never deleted
                Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, string.Format("Report of the web schedule '{0}' not found, the schedule is disabled", refSchedule.FilePath));
                disableWebSchedule(refSchedule, "Report not found");
            }
            else if (report == null)
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, string.Format("Report of schedule '{0}' not found, removing all schedules for the report GUID '{1}'", refSchedule.FilePath, refSchedule.ReportGUID));
                //Remove the schedules of the report (not the web schedules)
                var reportSchedules = _schedules.Values.Where(i => i.ReportGUID == refSchedule.ReportGUID && !i.IsWebSchedule).ToList();
                foreach (var schedule in reportSchedules)
                {
                    if (File.Exists(schedule.FilePath)) File.Delete(schedule.FilePath);
                    lock (_schedules)
                    {
                        _schedules.Remove(schedule.GUID);
                    }
                }
            }
            return report;
        }

        ReportSchedule getReportSchedule(Report report, string scheduleGUID)
        {
            ReportSchedule reportSchedule = report.Schedules.FirstOrDefault(i => i.GUID == scheduleGUID);
            if (reportSchedule == null)
            {
                //Remove the schedule (a web schedule is always injected in the report)
                var reportSchedules = _schedules.Values.Where(i => i.GUID == scheduleGUID && !i.IsWebSchedule).ToList();
                foreach (var schedule in reportSchedules)
                {
                    File.Delete(schedule.FilePath);
                    lock (_schedules)
                    {
                        _schedules.Remove(schedule.GUID);
                    }
                }
            }
            return reportSchedule;
        }

        private void ExecuteThread(object param)
        {
            try
            {
                var schedule = param as SealSchedule;
                var report = getScheduledReport(schedule);
                if (report != null)
                {
                    var reportSchedule = getReportSchedule(report, schedule.GUID);
                    if (reportSchedule != null)
                    {
                        if (!Repository.Instance.Configuration.OuterProcess)
                        {
                            ReportExecution.ExecuteReportSchedule(schedule.GUID, null, report);
                        }
                        else
                        {
                            //Execute using the task scheduler: SealTaskScheduler.exe on Windows, 'dotnet SealTaskScheduler.dll' elsewhere (no .exe published)
                            var isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
                            var fileName = isWindows ? Repository.SealTaskScheduler : Path.ChangeExtension(Repository.SealTaskScheduler, ".dll");
                            var directory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                            var path = Path.Combine(directory, fileName);
                            var arg = schedule.GUID;
                            if (!File.Exists(path))
                            {
                                //Try in the Core distribution
                                path = Path.Combine(directory, Repository.CoreInstallationSubDirectory, fileName);
                            }
#if DEBUG
                            if (!File.Exists(path))
                            {
                                //Try in debug folder
                                path = Path.Combine($@"C:\_dev\Seal-Report\Projects\SealTaskScheduler\bin\Debug\net{Environment.Version.Major}.0", fileName);
                            }

#endif
                            if (!File.Exists(path)) throw new Exception($"Unable to execute in Outer Process. {path} was not found.");

                            var workingDirectory = Path.GetDirectoryName(path);
                            if (!isWindows)
                            {
                                //Non-windows: full path of the dll, the current directory of the initiator is not its folder
                                arg = $"\"{path}\" {schedule.GUID}";
                                path = "dotnet";
                            }
                            Helper.WriteLogEntryScheduler(EventLogEntryType.Information, $"Executing schedule in outer process: {path} {arg}");

                            var sealSchedule = LoadSealSchedule(schedule.GUID);
                            if (sealSchedule == null)
                            {
                                Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, $"Schedule {schedule.GUID} was lost in report '{report.FilePath}':\r\nPlease edit the report to fix this.");
                            }
                            else
                            {
                                using var p = new Process
                                {
                                    StartInfo = new ProcessStartInfo
                                    {
                                    //    RedirectStandardOutput = true,
                                      //  UseShellExecute = false,
                                        CreateNoWindow = true,
                                        WindowStyle = ProcessWindowStyle.Hidden,
                                        FileName = path,
                                        Arguments = arg,
                                        WorkingDirectory = workingDirectory
                                    }
                                };
                                p.Start();
                                while (!p.HasExited && Running)
                                {
                                    Thread.Sleep(1000);
                                }
                            }
                        }

                        if (File.GetLastWriteTime(schedule.FilePath) == schedule.LastModification)
                        {
                            schedule.CalculateNextExecution();
                            SaveSchedule(schedule, report);
                            schedule.BeingExecuted = false;
                        }
                        else
                        {
                            //Schedule modified from another editor...
                            schedule.BeingExecuted = false;
                            loadSchedules();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Error, "Unexpected Scheduler Error:\r\n" + ex.Message + "\r\n" + ex.StackTrace);
                //A web schedule that cannot be prepared (e.g. output device deleted) is disabled
                var schedule = param as SealSchedule;
                if (schedule != null && schedule.IsWebSchedule && schedule.BeingExecuted) disableWebSchedule(schedule, ex.Message);
                else if (schedule != null && schedule.BeingExecuted)
                {
                    //The schedule is executed again at its next execution (it was never executed again until a restart of the scheduler)
                    try
                    {
                        schedule.CalculateNextExecution();
                        schedule.SaveToFile();
                    }
                    catch (Exception ex2)
                    {
                        Helper.WriteLogEntryScheduler(EventLogEntryType.Error, $"Unable to save the schedule '{schedule.FilePath}':\r\n{ex2.Message}");
                    }
                    schedule.BeingExecuted = false;
                }
            }
        }

        /// <summary>
        /// Disable a web schedule that cannot be executed anymore, the error is displayed to its owner
        /// </summary>
        static void disableWebSchedule(SealSchedule schedule, string error)
        {
            try
            {
                schedule.Enabled = false;
                schedule.LastError = error;
                schedule.LastExecution = DateTime.Now;
                schedule.LastDuration = -1;
                schedule.SaveToFile();
            }
            catch (Exception ex)
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Error, string.Format("Unable to disable the web schedule '{0}':\r\n{1}", schedule.FilePath, ex.Message));
            }
            schedule.BeingExecuted = false;
        }

        /// <summary>
        /// Run the scheduler
        /// </summary>
        public void Run()
        {
            try
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Information, $"Starting Report Scheduler (Repository '{Repository.Instance.RepositoryPath}')");
                Audit.LogEventAudit(AuditType.EventServer, "Starting Report Scheduler");
                var encryptionWarning = Repository.Instance.Configuration.EncryptionWarning;
                if (!string.IsNullOrEmpty(encryptionWarning)) Helper.WriteLogEntryScheduler(EventLogEntryType.Warning, "Encryption of the secrets: " + encryptionWarning);
                DateTime lastLoad = DateTime.MinValue;

                if (!Repository.Instance.UseSealScheduler)
                {
                    Helper.WriteLogEntryScheduler(EventLogEntryType.Error, "ERROR: The current Server Configuration 'Scheduler Mode' is set to Windows. This Scheduler will not run any report. Please check your configuration.");
                }
                else
                {
                    while (Running)
                    {
                        try
                        {
                            if (DateTime.Now > lastLoad.AddMinutes(1))
                            {
                                loadSchedules();
                                lastLoad = DateTime.Now;
                            }

                            foreach (var schedule in _schedules.Values.Where(i => !i.BeingExecuted))
                            {
                                if (schedule.IsReached())
                                {
                                    Debug.WriteLine("Running " + schedule.FilePath);
                                    schedule.BeingExecuted = true;
                                    Thread thread = new Thread(ExecuteThread);
                                    thread.Start(schedule);
                                }
                            }
                            Thread.Sleep(1000);
                        }
                        catch (Exception ex)
                        {
                            Helper.WriteLogEntryScheduler(EventLogEntryType.Error, ex.Message);
                        }
                    }
                    Helper.WriteLogEntryScheduler(EventLogEntryType.Information, "Report Scheduler is stopped");
                    Audit.LogEventAudit(AuditType.EventServer, "Report Scheduler is stopped");
                }
            }
            catch (Exception ex)
            {
                Helper.WriteLogEntryScheduler(EventLogEntryType.Information, "Unexpected Scheduler Error:\r\n" + ex.Message + "\r\n" + ex.StackTrace);
            }
            Running = false;
        }

        /// <summary>
        /// Stop the scheduler
        /// </summary>
        public void Shutdown()
        {
            Helper.WriteLogEntryScheduler(EventLogEntryType.Information, "Ending Report Scheduler");
            Running = false;
            Thread.Sleep(4000);
        }

        /// <summary>
        /// Save a schedule in the repository
        /// </summary>
        public void SaveSchedule(SealSchedule schedule, Report report)
        {
            loadSchedules();
            lock (_schedules)
            {
                if (_schedules.ContainsKey(schedule.GUID))
                {
                    File.Delete(_schedules[schedule.GUID].FilePath);
                    _schedules[schedule.GUID] = schedule;
                }
                else
                {
                    _schedules.Add(schedule.GUID, schedule);
                }

                //Remove repository path
                schedule.ReportPath = report.FilePath.Replace(Repository.Instance.ReportsFolder, "");
                schedule.SaveToFile();
            }
        }

        /// <summary>
        /// Delete a schedule from the repository
        /// </summary>
        public void DeleteSchedule(string guid)
        {
            loadSchedules();
            lock (_schedules)
            {
                if (_schedules.ContainsKey(guid))
                {
                    File.Delete(_schedules[guid].FilePath);
                    _schedules.Remove(guid);
                }
            }
        }

        /// <summary>
        /// Get a schedule from its identifier
        /// </summary>
        public SealSchedule GetSchedule(string guid)
        {
            loadSchedules();
            lock (_schedules)
            {
                if (_schedules.ContainsKey(guid))
                {
                    return _schedules[guid];
                }
            }
            return null;
        }

        /// <summary>
        /// Create a new schedule for a report
        /// </summary>
        public SealSchedule CreateSchedule(string guid, string name, Report report)
        {
            var sealSchedule = new SealSchedule() { GUID = guid };
            sealSchedule.ReportPath = report.FilePath;
            sealSchedule.ReportGUID = report.GUID;
            sealSchedule.FilePath = Path.Combine(report.Repository.SchedulesFolder, name) + ".xml";
            return sealSchedule;
        }

        /// <summary>
        /// List of repository schedules
        /// </summary>
        public List<SealSchedule> GetSchedules()
        {
            loadSchedules();
            return _schedules.Values.ToList();
        }
    }
}