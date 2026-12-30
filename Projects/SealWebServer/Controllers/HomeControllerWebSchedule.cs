//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Seal.Helpers;
using Seal.Model;

namespace SealWebServer.Controllers
{
    /// <summary>
    /// Web schedules: a user schedules a report he can execute. The schedule is stored in his personal folder (the report file is not modified)
    /// and executed by the Seal Report Scheduler with his security context (see SealSchedule.IsWebSchedule).
    /// </summary>
    public partial class HomeController
    {
        const string WebScheduleDateFormat = "yyyy-MM-ddTHH:mm";
        /// <summary>
        /// Destination of a web schedule executing only the tasks of the report (no output device)
        /// </summary>
        const string TasksOnlyLabel = "None (tasks only)";

        /// <summary>
        /// Returns the web schedules of the logged user
        /// </summary>
        public ActionResult SWIGetWebSchedules(string sessionId)
        {
            writeDebug("SWIGetWebSchedules");
            try
            {
                SetSessionId(sessionId);
                checkWebScheduleUser();
                return Json(getUserWebSchedules().OrderBy(i => i.Name).Select(i => toSWIWebSchedule(i, false)).ToList());
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Returns a web schedule to edit (a new one if guid is empty) with the output devices, folders and formats available
        /// </summary>
        public ActionResult SWIGetWebSchedule(string path, string guid, string sessionId)
        {
            writeDebug("SWIGetWebSchedule");
            try
            {
                SetSessionId(sessionId);
                checkWebScheduleUser();

                SealSchedule schedule = string.IsNullOrEmpty(guid) ? null : getUserWebSchedule(guid);
                if (schedule != null)
                {
                    path = schedule.WebPath;
                    //Report deleted or moved since the schedule was saved (the scheduler disables it): only the deletion is possible
                    if (!System.IO.File.Exists(getFullPath(path))) throw new ValidationException(Translate("The report of this schedule does not exist anymore: delete the schedule"));
                }
                var report = getWebScheduleReport(path, out string execPath);

                var result = new SWIWebScheduleEdit();
                foreach (var device in Repository.Devices.Where(i => WebUser.CanAccessDevice(i)))
                {
                    var swiDevice = new SWIWebScheduleDevice() { guid = device.GUID, name = Repository.TranslateDevice(device.Name, device.Name), type = getDeviceType(device), nozip = !device.CanSendZip };
                    if (device is OutputFileServerDevice fileServer && !string.IsNullOrEmpty(fileServer.Directories)) swiDevice.directories = fileServer.DirectoriesArray.ToList();
                    else if (device is OutputSharePointDevice sharePoint && !string.IsNullOrEmpty(sharePoint.Directories)) swiDevice.directories = sharePoint.DirectoriesArray.ToList();
                    result.devices.Add(swiDevice);
                }
                //A report having tasks can be scheduled without output: only its tasks are executed
                if (WebScheduleOutput.CanScheduleTasksOnly(report)) result.devices.Insert(0, new SWIWebScheduleDevice() { guid = "", name = Translate(TasksOnlyLabel), type = "none" });
                //Folders where the user can write the result
                foreach (var folder in WebUser.AllFolders.Where(i => (FolderRight)i.right == FolderRight.Edit && !i.IsRepository && i.type != "bin").OrderBy(i => i.IsPersonal ? 0 : 1).ThenBy(i => i.fullname))
                {
                    result.folders.Add(new SWIItem() { id = folder.path, val = folder.fullname });
                }
                foreach (var format in Repository.ResultAllowedFormats)
                {
                    result.formats.Add(new SWIItem() { id = ((int)format).ToString(), val = getFormatName(format) });
                }
                fillScheduleChoices(result);

                if (schedule != null)
                {
                    result.schedule = toSWIWebSchedule(schedule, true);
                    result.schedule.restrictions = schedule.Output.GetRestrictionsText(report);
                }
                else
                {
                    //New schedule with default values, that the Schedule Check Script can change (moment New)
                    //A report without model (e.g. a report having only tasks) is scheduled for its tasks by default
                    var device = (WebScheduleOutput.CanScheduleTasksOnly(report) && report.Models.Count == 0) ? result.devices.First() : result.devices.FirstOrDefault(i => i.type == "email") ?? result.devices.FirstOrDefault(i => i.type != "none");
                    var newSchedule = prepareNewWebSchedule(report, execPath, device?.guid).Schedule;
                    result.schedule = toSWIWebSchedule(newSchedule, true);
                    result.schedule.guid = null;
                    result.schedule.reportname = report.ExecutionName;
                    if (string.IsNullOrEmpty(result.schedule.folder))
                    {
                        var newDevice = result.devices.FirstOrDefault(i => i.guid == newSchedule.Output.DeviceGUID);
                        result.schedule.folder = newDevice?.type == "folder" ? result.folders.FirstOrDefault()?.id : newDevice?.directories.FirstOrDefault();
                    }
                }
                //The restriction values can be edited only if the report has prompted restrictions
                result.schedule.hasrestrictions = WebScheduleOutput.GetPromptedRestrictions(report).Count > 0;
                return Json(result);
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Creates or updates a web schedule of the logged user
        /// </summary>
        [ChangesData]
        public ActionResult SWISaveWebSchedule(string path, string schedule, string sessionId)
        {
            writeDebug("SWISaveWebSchedule");
            try
            {
                SetSessionId(sessionId);
                checkWebScheduleUser();
                var swiSchedule = JsonConvert.DeserializeObject<SWIWebSchedule>(schedule);

                SealSchedule sealSchedule = string.IsNullOrEmpty(swiSchedule.guid) ? null : getUserWebSchedule(swiSchedule.guid);
                if (sealSchedule != null) path = sealSchedule.WebPath;
                var report = getWebScheduleReport(path, out string execPath);

                bool isNew = sealSchedule == null;
                if (isNew) sealSchedule = new SealSchedule() { GUID = Guid.NewGuid().ToString(), Output = new WebScheduleOutput() };

                setWebSchedule(sealSchedule, swiSchedule, report, execPath);
                var refusal = Repository.Configuration.CheckSchedule(report, sealSchedule, ScheduleCheckMoment.Save, WebUser, isNew);
                if (refusal != null) throw new ValidationException(refusal);

                sealSchedule.SaveWebSchedule(WebUser);

                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"Web schedule '{sealSchedule.Name}' {(isNew ? "created" : "updated")} for '{WebUser.WebUserName}', report '{execPath}'");
                Audit.LogAudit(AuditType.EventServer, WebUser, execPath, $"Web schedule '{sealSchedule.Name}' {(isNew ? "created" : "updated")}");
                return Json(toSWIWebSchedule(sealSchedule, false));
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Removes the restriction values of a web schedule of the logged user: the default values of the report are used
        /// </summary>
        [ChangesData]
        public ActionResult SWIResetWebScheduleRestrictions(string guid, string sessionId)
        {
            writeDebug("SWIResetWebScheduleRestrictions");
            try
            {
                SetSessionId(sessionId);
                checkWebScheduleUser();
                var schedule = getUserWebSchedule(guid);
                getWebScheduleReport(schedule.WebPath, out _);
                schedule.Output.Restrictions.Clear();
                schedule.SaveToFile();

                Audit.LogAudit(AuditType.EventServer, WebUser, schedule.WebPath, $"Restrictions of the web schedule '{schedule.Name}' reset");
                return Json(new { Message = Translate("The default values of the report are used") });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Deletes a web schedule of the logged user
        /// </summary>
        [ChangesData]
        public ActionResult SWIDeleteWebSchedule(string guid, string sessionId)
        {
            writeDebug("SWIDeleteWebSchedule");
            try
            {
                SetSessionId(sessionId);
                checkWebScheduleUser();
                var schedule = getUserWebSchedule(guid);
                FileHelper.DeleteFile(schedule.FilePath);

                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"Web schedule '{schedule.Name}' deleted for '{WebUser.WebUserName}'");
                Audit.LogAudit(AuditType.EventServer, WebUser, schedule.WebPath, $"Web schedule '{schedule.Name}' deleted");
                return Json(new { Message = Translate("The schedule has been deleted") });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Saves the values of the prompted restrictions of a report executed to edit the restrictions of a web schedule (see SWExecuteReport scheduleRestrictions)
        /// </summary>
        public ActionResult ActionSaveWebScheduleRestrictions(string execution_guid, string sessionId)
        {
            writeDebug("ActionSaveWebScheduleRestrictions");
            try
            {
                if (!CheckExecutionAuthentication(sessionId)) return _loginContentResult;
                checkWebScheduleUser();
                var execution = getReportExecution(execution_guid);
                if (execution == null) throw new Exception(string.Format("No report execution found in session '{0}'", execution_guid));
                var report = execution.Report;
                if (string.IsNullOrEmpty(report.WebScheduleGUID)) throw new Exception("Error: the report is not executed for a schedule");
                if (report.IsExecuting) throw new ValidationException(Translate("The report is being executed"));

                var schedule = getUserWebSchedule(report.WebScheduleGUID);
                if (schedule.ReportGUID != report.GUID) throw new Exception("Error: invalid schedule for this report");
                //Check again the right to schedule the report
                getWebScheduleReport(schedule.WebPath, out _);

                //Values of the restrictions panel, checked as for an execution
                foreach (var restriction in report.AllRestrictions) restriction.ValidationErrors = "";
                report.IsNavigating = false;
                initInputRestrictions(report);
                execution.CheckInputRestrictions();
                if (report.HasValidationErrors || !string.IsNullOrEmpty(report.ExecutionErrors))
                {
                    var error = report.HasValidationErrors ? Translate("Please check the restriction values") : report.ExecutionErrors;
                    report.ExecutionErrors = "";
                    return Json(new { error, restrictions = execution.RenderRestrictionsPanel() });
                }

                schedule.Output.SetRestrictions(report);
                schedule.SaveToFile();

                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"Restrictions of the web schedule '{schedule.Name}' saved for '{WebUser.WebUserName}'");
                Audit.LogAudit(AuditType.EventServer, WebUser, schedule.WebPath, $"Restrictions of the web schedule '{schedule.Name}' saved");
                var text = schedule.Output.GetRestrictionsText(report);
                return Json(new { message = Translate("The restriction values have been saved for the schedule") + (string.IsNullOrEmpty(text) ? "" : ": " + text) });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Name of the sub-report displaying the executions of a report for the logged user (Repository\SubReports)
        /// </summary>
        const string ReportExecutionsSubReport = "Report Executions.srex";

        /// <summary>
        /// Executes the sub-report 'Report Executions' listing the executions of a report by the logged user (read from the audit database).
        /// The user must have the right to execute the report. The report path and the user are applied by the sub-report itself (WhereSQL of its table), the path is passed in Report.Tag.
        /// </summary>
        public ActionResult SWExecuteReportExecutions(string path, string sessionId)
        {
            writeDebug("SWExecuteReportExecutions");
            try
            {
                if (!CheckAuthentication(sessionId)) return _loginContentResult;
                if (!Repository.Configuration.AuditEnabled) throw new ValidationException(Translate("The audit is not enabled"));

                SWIFolder folder = getParentFolder(path);
                if (folder.right == 0) throw new Exception("Error: no right on this folder");
                var file = getFileDetail(path);
                if (file.right == 0) throw new Exception("Error: no right on this report or file");
                string execPath = file.isshortcut ? resolveShortcut(path, out _) : path;
                string filePath = getFullPath(execPath);
                if (!FileHelper.IsReportFile(filePath) || !System.IO.File.Exists(filePath)) throw new ValidationException(Translate("The report does not exist"));

                var subReportPath = Path.Combine(Repository.SubReportsFolder, ReportExecutionsSubReport);
                if (!System.IO.File.Exists(subReportPath)) throw new Exception($"Error: the report '{subReportPath}' does not exist");
                var repository = Repository.CreateFast();
                var report = Report.LoadFromFile(subReportPath, repository);
                report.Tag = filePath;
                report.Tag2 = Translate("Executions") + " - " + Repository.TranslateFileName(filePath);

                var execution = initReportExecution(report, null, null, false);
                execution.RenderHTMLDisplayForViewer();
                return getFileResult(report.HTMLDisplayFilePath, report);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        void checkWebScheduleUser()
        {
            checkSWIAuthentication();
            //The scheduler authenticates the owner from his login name
            if (!WebUser.CanUseWebSchedules) throw new ValidationException(Translate("You are not allowed to schedule reports"));
        }

        /// <summary>
        /// True if the 'My schedules' list is shown: the user has a folder where he can schedule reports, or he has already web schedules
        /// </summary>
        bool showWebSchedules()
        {
            if (!WebUser.CanUseWebSchedules) return false;
            //At login, the folders of the user are not built yet
            if (WebUser.Folders.Count == 0) WebUser.SetFolders();
            if (WebUser.AllFolders.Any(i => (FolderRight)i.right >= FolderRight.Schedule && !i.IsRepository && i.type != "bin")) return true;
            var folder = Repository.GetWebSchedulesFolder(WebUser);
            return Directory.Exists(folder) && Directory.GetFiles(folder, "*.xml").Length > 0;
        }

        /// <summary>
        /// Web schedules of the logged user, read from his personal folder
        /// </summary>
        List<SealSchedule> getUserWebSchedules()
        {
            return SealSchedule.LoadWebSchedules(WebUser);
        }

        SealSchedule getUserWebSchedule(string guid)
        {
            var result = getUserWebSchedules().FirstOrDefault(i => i.GUID == guid);
            if (result == null) throw new ValidationException(Translate("The schedule has not been found"));
            return result;
        }

        /// <summary>
        /// Returns the report to schedule after checking the right 'Edit schedules' of the user on the report (the target of a shortcut is scheduled)
        /// </summary>
        Report getWebScheduleReport(string path, out string execPath)
        {
            SWIFolder folder = getParentFolder(path);
            if (folder.right == 0) throw new Exception("Error: no right on this folder");
            //The reports of a Repository Folder are plain files that cannot be executed
            if (folder.IsRepository) throw new ValidationException(Translate("You have no right to schedule this report"));
            if (!System.IO.File.Exists(getFullPath(path))) throw new ValidationException(Translate("The report does not exist"));
            var file = getFileDetail(path);
            if (file.right == 0) throw new Exception("Error: no right on this report or file");
            int effRight = file.right;
            execPath = file.isshortcut ? resolveShortcut(path, out effRight) : path;
            if ((FolderRight)effRight < FolderRight.Schedule) throw new ValidationException(Translate("You have no right to schedule this report"));

            var filePath = getFullPath(execPath);
            if (!FileHelper.IsReportFile(filePath) || !System.IO.File.Exists(filePath)) throw new ValidationException(Translate("The report does not exist"));
            return Report.LoadFromFile(filePath, Repository, false);
        }

        static string getDeviceType(OutputDevice device)
        {
            if (device is OutputEmailDevice) return "email";
            if (device is OutputFolderDevice) return "folder";
            return "fileserver";
        }

        /// <summary>
        /// New web schedule of a report with the default values (daily at 8:00 from tomorrow, the email of the user, the format of the report),
        /// then changed by the Schedule Check Script (moment New) which can also set the label of the link of the outputs panel
        /// </summary>
        ScheduleCheck prepareNewWebSchedule(Report report, string execPath, string deviceGUID)
        {
            var start = DateTime.Today.AddDays(1).AddHours(8);
            var schedule = new SealSchedule()
            {
                Name = report.ExecutionName,
                Enabled = true,
                WebPath = execPath,
                ReportGUID = report.GUID,
                Type = TriggerType.Daily,
                Start = start,
                DaysInterval = 1,
                WeeksInterval = 1,
                Weekdays = new int[] { (int)start.DayOfWeek },
                Months = Enumerable.Range(1, 12).ToArray(),
                Days = new int[] { 1 },
                Output = new WebScheduleOutput()
                {
                    DeviceGUID = deviceGUID,
                    Format = Repository.ResultAllowedFormats.Contains(report.Format) ? report.Format : Repository.ResultAllowedFormats.FirstOrDefault(),
                    FileName = Repository.SealReportDisplayNameKeyword,
                    EmailTo = WebUser.Email
                }
            };
            return Repository.Configuration.PrepareNewSchedule(report, schedule, WebUser);
        }

        /// <summary>
        /// Folder path of a Folder device output: from the Web Report Server path to the path with the repository keywords
        /// </summary>
        string toOutputFolderPath(string swiPath)
        {
            var folder = getFolder(swiPath);
            if ((FolderRight)folder.right != FolderRight.Edit || folder.IsRepository || folder.type == "bin") throw new ValidationException(Translate("You have no right to write in this folder"));
            var physicalPath = getFullPath(folder.path).TrimEnd(Path.DirectorySeparatorChar);
            if (physicalPath.StartsWith(Repository.PersonalFolder, StringComparison.OrdinalIgnoreCase)) return Repository.SealPersonalRepositoryKeyword + physicalPath.Substring(Repository.PersonalFolder.Length);
            if (physicalPath.StartsWith(Repository.ReportsFolder, StringComparison.OrdinalIgnoreCase)) return Repository.SealReportsRepositoryKeyword + physicalPath.Substring(Repository.ReportsFolder.Length);
            throw new ValidationException(Translate("You have no right to write in this folder"));
        }

        /// <summary>
        /// Folder path of a Folder device output: from the path with the repository keywords to the Web Report Server path
        /// </summary>
        string fromOutputFolderPath(string folderPath)
        {
            var physicalPath = Repository.ReplaceRepositoryKeyword(folderPath);
            var personalFolder = Repository.GetPersonalFolder(WebUser);
            if (physicalPath.StartsWith(personalFolder, StringComparison.OrdinalIgnoreCase)) return SWIFolder.GetPersonalRoot() + physicalPath.Substring(personalFolder.Length);
            if (physicalPath.StartsWith(Repository.ReportsFolder, StringComparison.OrdinalIgnoreCase))
            {
                var result = physicalPath.Substring(Repository.ReportsFolder.Length);
                return string.IsNullOrEmpty(result) ? Path.DirectorySeparatorChar.ToString() : result;
            }
            return "";
        }

        string getFormatName(ReportFormat format)
        {
            return Repository.TranslateReport(Helper.GetEnumDescription(typeof(ReportFormat), format));
        }

        static string toDateString(DateTime date)
        {
            return date == DateTime.MinValue || date == DateTime.MaxValue ? "" : date.ToString(WebScheduleDateFormat, CultureInfo.InvariantCulture);
        }

        string toDisplayDate(DateTime date)
        {
            return date == DateTime.MinValue || date == DateTime.MaxValue ? "" : date.ToString("g", Repository.CultureInfo);
        }

        /// <summary>
        /// Duration in seconds displayed as '45 s', '2 min 05 s' or '1 h 02 min', empty if unknown
        /// </summary>
        static string toDisplayDuration(int seconds)
        {
            if (seconds < 0) return "";
            var duration = TimeSpan.FromSeconds(seconds);
            if (duration.TotalHours >= 1) return $"{(int)duration.TotalHours} h {duration.Minutes:00} min";
            if (duration.TotalMinutes >= 1) return $"{duration.Minutes} min {duration.Seconds:00} s";
            return $"{duration.Seconds} s";
        }

        SWIWebSchedule toSWIWebSchedule(SealSchedule schedule, bool forEdit)
        {
            var output = schedule.Output;
            var device = Repository.Devices.FirstOrDefault(i => i.GUID == output.DeviceGUID);
            var result = new SWIWebSchedule()
            {
                guid = schedule.GUID,
                name = schedule.Name,
                enabled = schedule.Enabled,
                path = schedule.WebPath,
                reportname = Repository.TranslateFileName(getFullPath(schedule.WebPath)),
                deviceguid = output.DeviceGUID,
                devicename = output.IsTasksOnly ? Translate(TasksOnlyLabel) : device != null ? Repository.TranslateDevice(device.Name, device.Name) : Translate("Unknown device"),
                devicetype = output.IsTasksOnly ? "none" : device != null ? getDeviceType(device) : "",
                format = output.Format,
                formatname = output.IsTasksOnly ? "" : getFormatName(output.Format),
                recurrence = getRecurrence(schedule),
                nextexecution = schedule.Enabled ? toDisplayDate(schedule.NextExecution) : "",
                lastexecution = toDisplayDate(schedule.LastExecution),
                lasterror = schedule.LastError,
                lastduration = schedule.LastExecution == DateTime.MinValue ? "" : toDisplayDuration(schedule.LastDuration),
                status = !schedule.Enabled ? "disabled" : schedule.LastExecution == DateTime.MinValue ? "never" : !string.IsNullOrEmpty(schedule.LastError) ? "error" : "ok",
                hasexecutions = Repository.Configuration.AuditEnabled
            };
            if (!forEdit) return result;

            result.folder = device is OutputFolderDevice ? (string.IsNullOrEmpty(output.FolderPath) ? "" : fromOutputFolderPath(output.FolderPath)) : output.FolderPath;
            result.file = string.IsNullOrEmpty(output.FileName) ? "" : output.FileName.Replace(Repository.SealReportDisplayNameKeyword, Repository.SealReportDisplayNameKeyword2);
            result.to = output.EmailTo;
            result.cc = output.EmailCC;
            result.bcc = output.EmailBCC;
            result.subject = output.EmailSubject;
            result.body = output.EmailBody;
            result.html = output.EmailHtmlBody;
            result.zip = output.ZipResult;
            result.haszippassword = !string.IsNullOrEmpty(output.ZipPassword);
            result.cancel = output.CancelIfNoRecords;
            setSWIRecurrence(result, schedule);
            return result;
        }

        /// <summary>
        /// Short description of the recurrence of a schedule
        /// </summary>
        string getRecurrence(SealSchedule schedule)
        {
            var culture = Repository.CultureInfo;
            var time = schedule.Start.ToString("t", culture);
            string result;
            switch (schedule.Type)
            {
                case TriggerType.Time:
                    result = Translate("One time") + " " + schedule.Start.ToString("g", culture);
                    break;
                case TriggerType.Daily:
                    result = (schedule.DaysInterval > 1 ? string.Format(Translate("Every {0} days"), schedule.DaysInterval) : Translate("Daily")) + " " + time;
                    break;
                case TriggerType.Weekly:
                    var days = string.Join(", ", schedule.Weekdays.OrderBy(i => i == 0 ? 7 : i).Select(i => culture.DateTimeFormat.AbbreviatedDayNames[i]));
                    result = (schedule.WeeksInterval > 1 ? string.Format(Translate("Every {0} weeks"), schedule.WeeksInterval) : Translate("Weekly")) + " (" + days + ") " + time;
                    break;
                default:
                    var monthDays = string.Join(", ", schedule.Days.OrderBy(i => i).Select(i => i == 32 ? Translate("Last") : i.ToString()));
                    var months = schedule.Months.Length == 12 ? "" : " - " + string.Join(", ", schedule.Months.OrderBy(i => i).Select(i => culture.DateTimeFormat.AbbreviatedMonthNames[i - 1]));
                    result = Translate("Monthly") + " (" + monthDays + months + ") " + time;
                    break;
            }
            if (schedule.RepeatInterval != TimeSpan.Zero) result += ", " + string.Format(Translate("repeated every {0} minutes"), (int)schedule.RepeatInterval.TotalMinutes);
            return result;
        }

        /// <summary>
        /// Checks and sets the definition of a web schedule from the Web Report Server
        /// </summary>
        void setWebSchedule(SealSchedule schedule, SWIWebSchedule swi, Report report, string execPath)
        {
            var output = schedule.Output;
            schedule.Name = string.IsNullOrWhiteSpace(swi.name) ? report.ExecutionName : swi.name.Trim();
            schedule.Enabled = swi.enabled;

            //Output
            output.FolderPath = null;
            output.FileName = null;
            output.EmailTo = output.EmailCC = output.EmailBCC = output.EmailSubject = output.EmailBody = null;
            output.EmailHtmlBody = false;
            if (string.IsNullOrEmpty(swi.deviceguid) && WebScheduleOutput.CanScheduleTasksOnly(report))
            {
                //Schedule for the tasks of the report only: no output
                output.DeviceGUID = null;
                output.CancelIfNoRecords = false;
                output.ZipResult = false;
                output.ZipPassword = null;
                setScheduleRecurrence(schedule, swi);
                schedule.SetWebOwner(WebUser, report, execPath);
                return;
            }
            var device = Repository.Devices.FirstOrDefault(i => i.GUID == swi.deviceguid);
            if (device == null || !WebUser.CanAccessDevice(device)) throw new ValidationException(Translate("Please select an output device"));
            if (!Repository.ResultAllowedFormats.Contains(swi.format)) throw new ValidationException(Translate("The format is not allowed"));
            output.DeviceGUID = device.GUID;
            output.Format = swi.format;
            output.CancelIfNoRecords = swi.cancel;
            //No ZIP for a device that does not send ZIP files (the option is hidden in the dialog)
            var zip = swi.zip && device.CanSendZip;
            output.ZipResult = zip;
            if (!zip || swi.removezippassword) output.ZipPassword = null;
            else if (!string.IsNullOrEmpty(swi.zippassword)) output.ZipPassword = swi.zippassword;

            if (device is OutputEmailDevice)
            {
                if (string.IsNullOrWhiteSpace(swi.to)) throw new ValidationException(Translate("Please define the email destination"));
                output.EmailTo = swi.to.Trim();
                output.EmailCC = swi.cc;
                output.EmailBCC = swi.bcc;
                output.EmailSubject = swi.subject;
                output.EmailBody = swi.body;
                output.EmailHtmlBody = swi.html;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(swi.file)) throw new ValidationException(Translate("Please define the file name"));
                if (swi.file.IndexOfAny(new char[] { '\\', '/' }) >= 0 || swi.file.Contains("..")) throw new ValidationException(Translate("The file name is invalid"));
                output.FileName = swi.file.Trim().Replace(Repository.SealReportDisplayNameKeyword2, Repository.SealReportDisplayNameKeyword);
                //The file name is formatted with the execution date time (e.g. {0:yyyy-MM-dd})
                try
                {
                    string.Format(output.FileName, DateTime.Now);
                }
                catch
                {
                    throw new ValidationException(Translate("The format of the execution date in the file name is invalid"));
                }
                if (device is OutputFolderDevice)
                {
                    if (string.IsNullOrEmpty(swi.folder)) throw new ValidationException(Translate("Please select a folder"));
                    output.FolderPath = toOutputFolderPath(swi.folder);
                }
                else
                {
                    var directories = (device is OutputFileServerDevice fileServer && !string.IsNullOrEmpty(fileServer.Directories)) ? fileServer.DirectoriesArray
                        : (device is OutputSharePointDevice sharePoint && !string.IsNullOrEmpty(sharePoint.Directories)) ? sharePoint.DirectoriesArray : null;
                    if (directories != null && !directories.Contains(swi.folder)) throw new ValidationException(Translate("Please select a directory"));
                    output.FolderPath = directories != null ? swi.folder : "/";
                }
            }

            //Schedule
            setScheduleRecurrence(schedule, swi);

            //Owner and report
            schedule.SetWebOwner(WebUser, report, execPath);
        }

        /// <summary>
        /// Checks and sets the recurrence of a schedule (web schedule or schedule of a report) from the Web Report Server
        /// </summary>
        void setScheduleRecurrence(SealSchedule schedule, SWIWebSchedule swi)
        {
            if (!DateTime.TryParseExact(swi.start, WebScheduleDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime start)) throw new ValidationException(Translate("The start date is invalid"));
            var end = DateTime.MinValue;
            if (!string.IsNullOrEmpty(swi.end))
            {
                if (!DateTime.TryParseExact(swi.end, WebScheduleDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out end)) throw new ValidationException(Translate("The end date is invalid"));
                if (end < start) throw new ValidationException(Translate("The end date is before the start date"));
            }
            if (!Enum.IsDefined(typeof(TriggerType), swi.type)) throw new ValidationException(Translate("The recurrence is invalid"));
            if (swi.interval < 1) throw new ValidationException(Translate("The interval must be greater than 0"));
            var weekdays = (swi.weekdays ?? new int[0]).Where(i => i >= 0 && i <= 6).Distinct().ToArray();
            var months = (swi.months ?? new int[0]).Where(i => i >= 1 && i <= 12).Distinct().ToArray();
            var days = (swi.days ?? new int[0]).Where(i => i >= 1 && i <= 32).Distinct().ToArray();
            if (swi.type == TriggerType.Weekly && weekdays.Length == 0) throw new ValidationException(Translate("Please select at least one day of the week"));
            if (swi.type == TriggerType.Monthly && (months.Length == 0 || days.Length == 0)) throw new ValidationException(Translate("Please select at least one month and one day"));
            if (swi.repeatinterval < 0 || swi.repeatduration < 0 || (swi.repeatduration > 0 && swi.repeatinterval > swi.repeatduration)) throw new ValidationException(Translate("Inconsistent duration or interval for the repetition"));

            schedule.Type = swi.type;
            schedule.Start = start;
            schedule.End = end;
            schedule.DaysInterval = swi.type == TriggerType.Daily ? swi.interval : 1;
            schedule.WeeksInterval = swi.type == TriggerType.Weekly ? swi.interval : 1;
            if (weekdays.Length > 0) schedule.Weekdays = weekdays;
            if (months.Length > 0) schedule.Months = months;
            if (days.Length > 0) schedule.Days = days;
            schedule.RepeatInterval = TimeSpan.FromMinutes(swi.repeatinterval);
            schedule.RepeatDuration = swi.repeatinterval > 0 ? TimeSpan.FromMinutes(swi.repeatduration) : TimeSpan.Zero;
            schedule.CalculateNextExecution();
        }

        /// <summary>
        /// Days of the week and months proposed to edit a schedule
        /// </summary>
        void fillScheduleChoices(SWIWebScheduleEdit result)
        {
            var culture = Repository.CultureInfo;
            for (int i = 0; i < 7; i++) result.weekdays.Add(new SWIItem() { id = i.ToString(), val = culture.DateTimeFormat.DayNames[i] });
            for (int i = 1; i <= 12; i++) result.months.Add(new SWIItem() { id = i.ToString(), val = culture.DateTimeFormat.MonthNames[i - 1] });
        }

        /// <summary>
        /// Recurrence of a schedule to edit
        /// </summary>
        static void setSWIRecurrence(SWIWebSchedule result, SealSchedule schedule)
        {
            result.type = schedule.Type;
            result.start = toDateString(schedule.Start);
            result.end = toDateString(schedule.End);
            result.interval = schedule.Type == TriggerType.Weekly ? schedule.WeeksInterval : schedule.DaysInterval;
            result.weekdays = schedule.Weekdays;
            result.months = schedule.Months;
            result.days = schedule.Days;
            result.repeatinterval = (int)schedule.RepeatInterval.TotalMinutes;
            result.repeatduration = (int)schedule.RepeatDuration.TotalMinutes;
        }

        #region Schedules of the report file

        /*
         * Schedules defined in the report file (ReportSchedule, e.g. a 'Schedule for Tasks' without output): a user having the right Edit on the report
         * can change their name, state and recurrence, or delete them, from the panel of the report. The report file is saved (its schedules are
         * synchronized with the Seal Report Scheduler). The output of a schedule is edited with the Report Designer only.
         */

        /// <summary>
        /// True if the user can edit the schedules defined in the report file: right Edit on the report, Seal Report Scheduler
        /// </summary>
        bool canEditReportSchedules(SWIFolder folder, int effRight)
        {
            return Repository.UseSealScheduler && !WebUser.IsGuest && !folder.IsRepository && (FolderRight)effRight >= FolderRight.Edit;
        }

        /// <summary>
        /// Returns the report of a schedule defined in a report file after checking the right Edit of the user on the report (the target of a shortcut is edited)
        /// </summary>
        Report getReportScheduleReport(string path, out string execPath)
        {
            checkSWIAuthentication();
            SWIFolder folder = getParentFolder(path);
            if (folder.right == 0) throw new Exception("Error: no right on this folder");
            if (!System.IO.File.Exists(getFullPath(path))) throw new ValidationException(Translate("The report does not exist"));
            var file = getFileDetail(path);
            if (file.right == 0) throw new Exception("Error: no right on this report or file");
            int effRight = file.right;
            execPath = file.isshortcut ? resolveShortcut(path, out effRight) : path;
            if (!canEditReportSchedules(folder, effRight)) throw new ValidationException(Translate("You have no right to edit the schedules of this report"));

            var filePath = getFullPath(execPath);
            if (!FileHelper.IsReportFile(filePath) || !System.IO.File.Exists(filePath)) throw new ValidationException(Translate("The report does not exist"));
            return Report.LoadFromFile(filePath, Repository, false);
        }

        ReportSchedule getReportSchedule(Report report, string guid)
        {
            var result = report.Schedules.FirstOrDefault(i => i.GUID == guid);
            if (result == null) throw new ValidationException(Translate("The schedule has not been found"));
            return result;
        }

        /// <summary>
        /// Schedules of the report file displayed in the panel of the report
        /// </summary>
        List<SWIWebSchedule> getSWIReportSchedules(Report report, string path)
        {
            return report.Schedules.Where(i => !i.IsWebSchedule).OrderBy(i => i.Name).Select(i => toSWIReportSchedule(report, i, path, false)).ToList();
        }

        SWIWebSchedule toSWIReportSchedule(Report report, ReportSchedule reportSchedule, string path, bool forEdit)
        {
            var schedule = reportSchedule.SealSchedule;
            var output = reportSchedule.Output;
            var sequencer = string.IsNullOrEmpty(reportSchedule.ScheduleSequencerGUID) ? null : Repository.Configuration.GetSequencerReportSchedules().FirstOrDefault(i => i.GUID == reportSchedule.ScheduleSequencerGUID);
            var result = new SWIWebSchedule()
            {
                guid = reportSchedule.GUID,
                name = reportSchedule.Name,
                enabled = schedule.Enabled,
                path = path,
                reportname = Repository.TranslateFileName(report.FilePath),
                isreport = true,
                istasks = reportSchedule.IsTasksSchedule,
                outputname = output != null ? report.TranslateOutputName(output.Name) : "",
                sequencer = sequencer?.Name,
                recurrence = sequencer != null ? string.Format(Translate("Triggered by the sequencer schedule '{0}'"), sequencer.Name) : getRecurrence(schedule),
                nextexecution = schedule.Enabled && sequencer == null ? toDisplayDate(schedule.NextExecution) : "",
                lastexecution = toDisplayDate(schedule.LastExecution),
                lasterror = schedule.LastError,
                status = !schedule.Enabled ? "disabled" : schedule.LastExecution == DateTime.MinValue ? "never" : !string.IsNullOrEmpty(schedule.LastError) ? "error" : "ok",
            };
            if (forEdit) setSWIRecurrence(result, schedule);
            return result;
        }

        /// <summary>
        /// Returns a schedule defined in a report file to edit
        /// </summary>
        public ActionResult SWIGetReportSchedule(string path, string guid, string sessionId)
        {
            writeDebug("SWIGetReportSchedule");
            try
            {
                SetSessionId(sessionId);
                var report = getReportScheduleReport(path, out _);
                var result = new SWIWebScheduleEdit();
                fillScheduleChoices(result);
                result.schedule = toSWIReportSchedule(report, getReportSchedule(report, guid), path, true);
                return Json(result);
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Saves the name, state and recurrence of a schedule defined in a report file, then the report file
        /// </summary>
        [ChangesData]
        public ActionResult SWISaveReportSchedule(string path, string schedule, string sessionId)
        {
            writeDebug("SWISaveReportSchedule");
            try
            {
                SetSessionId(sessionId);
                var swiSchedule = JsonConvert.DeserializeObject<SWIWebSchedule>(schedule);
                var report = getReportScheduleReport(path, out string execPath);
                var reportSchedule = getReportSchedule(report, swiSchedule.guid);
                if (string.IsNullOrWhiteSpace(swiSchedule.name)) throw new ValidationException(Translate("Please define a name"));

                var savedXml = report.GetXml();
                reportSchedule.Name = swiSchedule.name.Trim();
                //Same check as the other ways to write a report
                var messages = ReportCodeGuard.Check(report.GetXml(), savedXml, WebUser.ReportCodeLevel, null, WebUser);
                if (messages.Count > 0)
                {
                    ReportCodeGuard.LogRefusal(WebUser, execPath, WebUser.ReportCodeLevel, messages, "Web schedule");
                    throw new ValidationException(string.Join("; ", messages));
                }
                var sealSchedule = reportSchedule.SealSchedule;
                sealSchedule.Enabled = swiSchedule.enabled;
                //The recurrence of a schedule triggered by the sequencer report is not used
                if (string.IsNullOrEmpty(reportSchedule.ScheduleSequencerGUID)) setScheduleRecurrence(sealSchedule, swiSchedule);
                report.SchedulesModified = true;
                report.SaveToFile();

                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"Schedule '{reportSchedule.Name}' of the report '{execPath}' updated by '{WebUser.WebUserName}'");
                Audit.LogAudit(AuditType.EventServer, WebUser, execPath, $"Schedule '{reportSchedule.Name}' of the report updated");
                return Json(toSWIReportSchedule(report, reportSchedule, path, false));
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        /// <summary>
        /// Deletes a schedule defined in a report file, then saves the report file
        /// </summary>
        [ChangesData]
        public ActionResult SWIDeleteReportSchedule(string path, string guid, string sessionId)
        {
            writeDebug("SWIDeleteReportSchedule");
            try
            {
                SetSessionId(sessionId);
                var report = getReportScheduleReport(path, out string execPath);
                var reportSchedule = getReportSchedule(report, guid);
                report.RemoveSchedule(reportSchedule);
                report.SaveToFile();

                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, $"Schedule '{reportSchedule.Name}' of the report '{execPath}' deleted by '{WebUser.WebUserName}'");
                Audit.LogAudit(AuditType.EventServer, WebUser, execPath, $"Schedule '{reportSchedule.Name}' of the report deleted");
                return Json(new { Message = Translate("The schedule has been deleted") });
            }
            catch (Exception ex)
            {
                return HandleSWIException(ex);
            }
        }

        #endregion
    }
}
