// Web schedules: a user schedules a report he can execute (one output + one schedule).
// The schedule is stored in his personal folder and executed by the Seal Report Scheduler with his security context.
declare var displayNameKeyword: string;

namespace SWISchedule {
    var _edit: any = null;
    var _onSaved: (() => void) | null = null;

    //Repeat choices in minutes (0 = no repetition / indefinitely)
    const RepeatIntervals = [0, 5, 10, 15, 30, 60, 120, 240, 480, 720];
    const RepeatDurations = [0, 60, 120, 240, 480, 720, 1440];

    //Status of a schedule in the 'My schedules' list (see SWIWebSchedule.status)
    const StatusTexts: { [status: string]: string } = { disabled: "Disabled", never: "Never executed", error: "Error", ok: "Success" };
    const StatusBadges: { [status: string]: string } = { disabled: "text-bg-secondary", never: "text-bg-light border", error: "text-bg-danger", ok: "text-bg-success" };

    /** Refreshes the reports of the current folder: the schedule icon of the report may have changed */
    function refreshReports() {
        if (_main._currentView == "folders" && _main._folder) _main.ReloadReportsTable();
    }

    function minutesText(minutes: number, zeroText: string): string {
        if (minutes == 0) return SWIUtil.tr2(zeroText);
        if (minutes % 1440 == 0) return (minutes / 1440) + " " + SWIUtil.tr2(minutes == 1440 ? "day" : "days");
        if (minutes % 60 == 0) return (minutes / 60) + " " + SWIUtil.tr2(minutes == 60 ? "hour" : "hours");
        return minutes + " " + SWIUtil.tr2("minutes");
    }

    /** Editable combo of a repetition: the input shows the value, the dropdown proposes the choices */
    function initRepeatCombo(id: string, choices: number[], value: number, zeroText: string) {
        $("#" + id).val(minutesText(value, zeroText));
        var $dropdown = $("#" + id + "-dropdown");
        $dropdown.empty();
        choices.forEach(function (m) {
            $dropdown.append($("<li>").append($("<a class='dropdown-item' href='#'>").text(minutesText(m, zeroText))));
        });
        $dropdown.find("a").unbind("click").on("click", function (e) {
            e.preventDefault();
            $("#" + id).val($(this).text()).trigger("focus");
        });
    }

    /** Minutes of a repetition entered as free text: '45 minutes', '3 hours', '2 days' (translated or English units, abbreviations accepted) or a number of minutes. Returns NaN if invalid */
    function parseMinutes(text: string, zeroText: string): number {
        text = (text || "").trim().toLowerCase();
        if (text == "" || text == SWIUtil.tr2(zeroText).toLowerCase() || text == zeroText.toLowerCase()) return 0;
        var match = /^(\d+)\s*(.*)$/.exec(text);
        if (!match) return NaN;
        var value = parseInt(match[1]);
        var unit = match[2].trim().replace(/\.$/, "");
        if (unit == "") return value;
        var units: [string, number][] = [["minute", 1], ["minutes", 1], ["hour", 60], ["hours", 60], ["day", 1440], ["days", 1440]];
        for (var i = 0; i < units.length; i++) {
            var names = [SWIUtil.tr2(units[i][0]).toLowerCase(), units[i][0]];
            if (names.some(function (name) { return name.indexOf(unit) == 0; })) return value * units[i][1];
        }
        return NaN;
    }

    function fillSelect($select: JQuery, items: any[], value: any) {
        $select.empty();
        items.forEach(function (item: any) {
            $select.append($("<option>").val(item.id).text(item.val));
        });
        if (value !== undefined && value !== null) $select.val(String(value));
    }

    function fillChecks($container: JQuery, prefix: string, items: any[], values: number[]) {
        $container.empty();
        items.forEach(function (item: any) {
            var id = prefix + item.id;
            var $div = $("<div class='form-check form-check-inline'>");
            $div.append($("<input type='checkbox' class='form-check-input'>").attr("id", id).val(item.id).prop("checked", values && values.indexOf(parseInt(item.id)) >= 0));
            $div.append($("<label class='form-check-label small'>").attr("for", id).text(item.val));
            $container.append($div);
        });
    }

    function getChecks($container: JQuery): number[] {
        var result: number[] = [];
        $container.find("input:checked").each(function () { result.push(parseInt($(this).val() as string)); });
        return result;
    }

    function currentDevice(): any {
        var guid = $("#webschedule-device").val();
        return _edit.devices.find(function (d: any) { return d.guid == guid; });
    }

    /** Fills the folder list according to the device: folders of the user for a Folder device, directories for a File Server or SharePoint device */
    function initFolders(value: string) {
        var device = currentDevice();
        var items: any[] = [];
        if (device && device.type == "folder") items = _edit.folders;
        else if (device && device.directories) items = device.directories.map(function (d: string) { return { id: d, val: d }; });
        fillSelect($("#webschedule-folder"), items, value);
        if (!$("#webschedule-folder").val() && items.length > 0) $("#webschedule-folder").val(items[0].id);
        SWIUtil.ShowHideControl($("#webschedule-folder").parent(), items.length > 0);
    }

    function refreshControls() {
        var device = currentDevice();
        var isEmail = device && device.type == "email";
        //'none': schedule for the tasks of the report only, no output
        var hasOutput = device && device.type != "none";
        SWIUtil.ShowHideControl($(".webschedule-output"), hasOutput);
        SWIUtil.ShowHideControl($(".webschedule-email"), isEmail);
        SWIUtil.ShowHideControl($(".webschedule-file"), hasOutput && !isEmail);
        //Device that sends no ZIP file (e.g. a mail service refusing them): no option to compress the result
        var canZip = hasOutput && !device.nozip;
        if (!canZip) $("#webschedule-zip").prop("checked", false);
        SWIUtil.ShowHideControl($("#webschedule-zip").closest(".col-sm-4"), canZip);
        SWIUtil.ShowHideControl($(".webschedule-zip"), canZip && $("#webschedule-zip").is(":checked"));
        SWIUtil.ShowHideControl($("#webschedule-removezippassword-div"), _edit.schedule.haszippassword);

        var type = parseInt($("#webschedule-type").val() as string);
        SWIUtil.ShowHideControl($(".webschedule-interval"), type == 2 || type == 3);
        SWIUtil.ShowHideControl($(".webschedule-weekly"), type == 3);
        SWIUtil.ShowHideControl($(".webschedule-monthly"), type == 4);
        $("#webschedule-interval-label").text(SWIUtil.tr2(type == 3 ? "Recur every (weeks)" : "Recur every (days)"));
    }

    function showError(data: any) {
        $("#webschedule-error").removeClass("d-none").text(SWIUtil.HtmlDecode(data.error));
        //the error is displayed at the top of the dialog body, which may be scrolled down to the Save button
        $("#webschedule-dialog .modal-body").scrollTop(0);
        if (!data.authenticated) location.reload();
    }

    /** Opens the schedule dialog: a new schedule of the report 'path' if guid is empty.
     *  If isReport is true, the schedule is defined in the report file (e.g. Schedule for Tasks): only its name, state and recurrence are edited */
    export function Edit(path: string, guid: string, onSaved?: () => void, isReport?: boolean) {
        $outputPanel.hide();
        _onSaved = onSaved || null;
        SWIUtil.ShowModal($waitDialog);
        var getSchedule = isReport ? _gateway.GetReportSchedule : _gateway.GetWebSchedule;
        getSchedule.call(_gateway, path, guid, function (data: any) {
            SWIUtil.HideModal($waitDialog);
            data.devices = data.devices || [];
            data.folders = data.folders || [];
            data.formats = data.formats || [];
            _edit = data;
            var s = data.schedule;
            $("#webschedule-error").addClass("d-none").text("");
            $("#webschedule-title").text((s.isreport ? SWIUtil.tr2("Schedule of the report") : s.guid ? SWIUtil.tr2("Schedule") : SWIUtil.tr2("New schedule")) + ": " + s.reportname);
            //Schedule of the report file: no output to edit, no recurrence if it is triggered by the sequencer report
            SWIUtil.ShowHideControl($("#webschedule-result-block"), !s.isreport);
            SWIUtil.ShowHideControl($("#webschedule-recurrence-block"), !s.sequencer);
            var info = "";
            if (s.isreport) {
                info = s.istasks ? SWIUtil.tr2("Schedule for the tasks of the report (no output).") : SWIUtil.tr2("Schedule of the output") + " '" + s.outputname + "'. " + SWIUtil.tr2("The output is edited with the Report Designer.");
                if (s.sequencer) info += " " + s.recurrence + ".";
            }
            $("#webschedule-report-info").text(info);
            SWIUtil.ShowHideControl($("#webschedule-report-info"), !!info);
            $("#webschedule-name").val(s.name);
            $("#webschedule-enabled").prop("checked", s.enabled);

            fillSelect($("#webschedule-device"), data.devices.map(function (d: any) { return { id: d.guid, val: d.name }; }), s.deviceguid);
            fillSelect($("#webschedule-format"), data.formats, s.format);
            $("#webschedule-to").val(s.to);
            $("#webschedule-cc").val(s.cc);
            $("#webschedule-bcc").val(s.bcc);
            $("#webschedule-subject").val(s.subject);
            $("#webschedule-body").val(s.body);
            $("#webschedule-html").prop("checked", s.html);
            initFolders(s.folder);
            $("#webschedule-file").val(s.file);
            $("#webschedule-zip").prop("checked", s.zip);
            $("#webschedule-zippassword").val("").attr("placeholder", SWIUtil.tr2(s.haszippassword ? "Password unchanged" : "Zip password"));
            $("#webschedule-removezippassword").prop("checked", false);
            $("#webschedule-cancel").prop("checked", s.cancel);

            $("#webschedule-type").val(String(s.type));
            $("#webschedule-start").val(s.start);
            $("#webschedule-end").val(s.end);
            $("#webschedule-interval").val(s.interval);
            fillChecks($("#webschedule-weekdays"), "webschedule-weekday-", data.weekdays, s.weekdays);
            fillChecks($("#webschedule-months"), "webschedule-month-", data.months, s.months);
            var days: any[] = [];
            for (var i = 1; i <= 31; i++) days.push({ id: String(i), val: String(i) });
            days.push({ id: "32", val: SWIUtil.tr2("Last") });
            fillChecks($("#webschedule-days"), "webschedule-day-", days, s.days);
            initRepeatCombo("webschedule-repeatinterval", RepeatIntervals, s.repeatinterval || 0, "None");
            initRepeatCombo("webschedule-repeatduration", RepeatDurations, s.repeatduration || 0, "Indefinitely");
            if (s.repeatinterval > 0) $("#webschedule-advanced").addClass("show");
            else $("#webschedule-advanced").removeClass("show");

            $("#webschedule-device").unbind("change").on("change", function () {
                initFolders("");
                refreshControls();
            });
            $("#webschedule-type,#webschedule-zip").unbind("change").on("change", refreshControls);
            //File names proposed in the editable combo: the name is formatted with the execution date time ({0:format})
            var $files = $("#webschedule-file-dropdown");
            $files.empty();
            [displayNameKeyword, s.reportname].forEach(function (name: string) {
                ["", "_{0:yyyy_MM_dd}", "_{0:yyyy_MM_dd HH_mm_ss}"].forEach(function (suffix) {
                    $files.append($("<li>").append($("<a class='dropdown-item' href='#'>").text(name + suffix)));
                });
            });
            $files.find("a").unbind("click").on("click", function (e) {
                e.preventDefault();
                $("#webschedule-file").val($(this).text()).trigger("focus");
            });

            SWIUtil.ShowHideControl($("#webschedule-delete"), s.guid);
            $("#webschedule-delete").unbind("click").on("click", function () {
                confirmDelete(s, function () { SWIUtil.HideModal($("#webschedule-dialog")); });
            });

            //Restrictions: the values are edited on the restrictions panel of the report, opened in another window
            var setRestrictionsText = function (text: string) {
                $("#webschedule-restrictions").text(text ? text : SWIUtil.tr2("Default values of the report"));
                SWIUtil.ShowHideControl($("#webschedule-restrictions-reset"), !!(s.guid && text));
            };
            setRestrictionsText(s.restrictions);
            //no restriction block if the report has no prompted restriction
            SWIUtil.ShowHideControl($("#webschedule-restrictions-block"), s.hasrestrictions);
            $("#webschedule-restrictions-edit").unbind("click").on("click", function () {
                $("#webschedule-error").addClass("d-none");
                var schedule = readSchedule();
                if (!checkSchedule(schedule)) return;
                //window opened during the click (not blocked as a popup), the report is loaded once the schedule is saved
                var target = "webschedule_restrictions_" + Date.now();
                var win = window.open("about:blank", target);
                _gateway.SaveWebSchedule(s.path, schedule, function (result) {
                    SWIUtil.HideModal($("#webschedule-dialog"));
                    _gateway.EditWebScheduleRestrictions(result.path, result.guid, target);
                    SWIUtil.ShowMessage("alert-info", SWIUtil.tr("Edit the restrictions in the report window, then click on 'Save for the schedule'"), 10000);
                    if (_onSaved) _onSaved();
                    refreshReports();
                }, function (data) {
                    if (win) win.close();
                    showError(data);
                });
            });
            $("#webschedule-restrictions-reset").unbind("click").on("click", function () {
                _gateway.ResetWebScheduleRestrictions(s.guid, function (data) {
                    setRestrictionsText("");
                    SWIUtil.ShowMessage("alert-success", data.Message, 5000);
                }, showError);
            });

            var readSchedule = function (): any {
                return {
                    guid: s.guid,
                    name: $("#webschedule-name").val(),
                    enabled: $("#webschedule-enabled").is(":checked"),
                    deviceguid: $("#webschedule-device").val(),
                    //no format for a schedule of the report file (output not edited)
                    format: parseInt($("#webschedule-format").val() as string) || 0,
                    folder: $("#webschedule-folder").val(),
                    file: $("#webschedule-file").val(),
                    to: $("#webschedule-to").val(),
                    cc: $("#webschedule-cc").val(),
                    bcc: $("#webschedule-bcc").val(),
                    subject: $("#webschedule-subject").val(),
                    body: $("#webschedule-body").val(),
                    html: $("#webschedule-html").is(":checked"),
                    zip: $("#webschedule-zip").is(":checked"),
                    zippassword: $("#webschedule-zippassword").val(),
                    removezippassword: $("#webschedule-removezippassword").is(":checked"),
                    cancel: $("#webschedule-cancel").is(":checked"),
                    type: parseInt($("#webschedule-type").val() as string),
                    start: $("#webschedule-start").val(),
                    end: $("#webschedule-end").val(),
                    interval: parseInt($("#webschedule-interval").val() as string) || 0,
                    weekdays: getChecks($("#webschedule-weekdays")),
                    months: getChecks($("#webschedule-months")),
                    days: getChecks($("#webschedule-days")),
                    repeatinterval: parseMinutes($("#webschedule-repeatinterval").val() as string, "None"),
                    repeatduration: parseMinutes($("#webschedule-repeatduration").val() as string, "Indefinitely")
                };
            };

            /** Checks the values that are converted in the browser, displays the error if any */
            var checkSchedule = function (schedule: any): boolean {
                var invalid = isNaN(schedule.repeatinterval) ? $("#webschedule-repeatinterval").val() : isNaN(schedule.repeatduration) ? $("#webschedule-repeatduration").val() : null;
                if (invalid === null) return true;
                $("#webschedule-advanced").addClass("show");
                showError({ error: SWIUtil.tr2("Invalid value for the repetition") + ": '" + invalid + "'", authenticated: true });
                return false;
            };

            $("#webschedule-save").unbind("click").on("click", function () {
                $("#webschedule-error").addClass("d-none");
                var schedule = readSchedule();
                if (!checkSchedule(schedule)) return;
                var saveSchedule = s.isreport ? _gateway.SaveReportSchedule : _gateway.SaveWebSchedule;
                saveSchedule.call(_gateway, s.path, schedule, function (result: any) {
                    SWIUtil.HideModal($("#webschedule-dialog"));
                    var message = SWIUtil.tr("The schedule has been saved");
                    if (result.nextexecution) message += ". " + SWIUtil.tr("Next execution") + ": " + result.nextexecution;
                    SWIUtil.ShowMessage("alert-success", message, 5000);
                    if (_onSaved) _onSaved();
                    refreshReports();
                }, showError);
            });

            refreshControls();
            SWIUtil.ShowModal($("#webschedule-dialog"));
        }, function (data) {
            SWIUtil.HideModal($waitDialog);
            SWIUtil.ShowMessage("alert-danger", data.error, 0);
        });
    }

    function confirmDelete(schedule: any, onDeleted?: () => void) {
        $("#message-title").html(SWIUtil.tr("Warning"));
        $("#message-text").text(SWIUtil.tr2("Do you really want to delete the schedule") + " '" + schedule.name + "' ?");
        $("#message-cancel-button").html(SWIUtil.tr("Cancel"));
        $("#message-ok-button").html(SWIUtil.tr("OK"));
        $("#message-ok-button").unbind("click").on("click", function () {
            SWIUtil.HideModal($("#message-dialog"));
            var onDelete = function (data: any) {
                SWIUtil.ShowMessage("alert-success", data.Message, 5000);
                if (onDeleted) onDeleted();
                if (_onSaved) _onSaved();
                refreshReports();
            };
            if (schedule.isreport) _gateway.DeleteReportSchedule(schedule.path, schedule.guid, onDelete);
            else _gateway.DeleteWebSchedule(schedule.guid, onDelete);
        });
        SWIUtil.ShowModal($("#message-dialog"));
    }

    function actionButton(icon: string, title: string, cssClass: string): JQuery {
        return $("<button type='button' class='btn btn-sm py-0 " + cssClass + "'>").attr("title", SWIUtil.tr2(title)).append($("<i>").addClass(icon));
    }

    /** Loads the web schedules of the user in the 'My schedules' dialog */
    function loadList() {
        _gateway.GetWebSchedules(function (schedules) {
            var $body = $("#webschedules-table tbody");
            $body.empty();
            SWIUtil.ShowHideControl($("#webschedules-table"), schedules.length > 0);
            SWIUtil.ShowHideControl($("#webschedules-none"), schedules.length == 0);
            schedules.forEach(function (s: any) {
                //Report under the name, the file names of the reports are long and without spaces
                var $name = $("<td style='overflow-wrap:anywhere;min-width:12rem'>").attr("title", s.path).append($("<div class='fw-semibold'>").text(s.name));
                if (s.reportname != s.name) $name.append($("<div class='small text-muted'>").text(s.reportname));

                var $next = $("<td class='text-nowrap'>").text(s.enabled ? s.nextexecution : "");

                //Last execution: date, then status and duration
                var $badge = $("<span class='badge'>").addClass(StatusBadges[s.status]).text(SWIUtil.tr2(StatusTexts[s.status]));
                //Error of the last execution, or reason of the deactivation by the scheduler (e.g. report deleted)
                if (s.lasterror) $badge.attr("title", s.lasterror);
                var $last = $("<td class='text-nowrap'>");
                if (s.lastexecution) $last.append($("<div>").text(s.lastexecution));
                $last.append($badge);
                if (s.lastduration) $last.append($("<span class='small text-muted ms-2'>").text(s.lastduration));

                var $actions = $("<td class='text-end text-nowrap'>");
                var $edit = actionButton("fa-solid fa-pen", "Edit", "btn-outline-secondary");
                $edit.on("click", function () { Edit(s.path, s.guid, loadList); });
                var $execute = actionButton("fa-solid fa-play", "Execute now", "btn-outline-success");
                $execute.on("click", function () { _gateway.ExecuteWebSchedule(s.path, s.guid); });
                var $delete = actionButton("fa-solid fa-trash", "Delete", "btn-outline-danger");
                $delete.on("click", function () { confirmDelete(s, loadList); });
                $actions.append($edit).append(" ").append($execute).append(" ");
                if (s.hasexecutions) {
                    var $executions = actionButton("fa-solid fa-list-check", "Executions of the report", "btn-outline-secondary");
                    $executions.on("click", function () { _gateway.ExecuteReportExecutions(s.path); });
                    $actions.append($executions).append(" ");
                }
                $actions.append($delete);

                $body.append($("<tr>")
                    .append($name)
                    .append($("<td>").text(s.devicename + (s.formatname ? " (" + s.formatname + ")" : "")))
                    .append($("<td>").text(s.recurrence))
                    .append($next)
                    .append($last)
                    .append($actions));
            });
        });
    }

    /** Opens the 'My schedules' dialog */
    export function ShowList() {
        $outputPanel.hide();
        _onSaved = loadList;
        loadList();
        SWIUtil.ShowModal($("#webschedules-dialog"));
    }

    /** Fills the schedules panel of a report: schedules defined in the report, web schedules of the user and the 'New schedule...' item. onChanged is called after a save or a delete */
    export function FillPanel($panel: JQuery, path: string, data: any, onChanged?: () => void) {
        //Schedules defined in the report file (e.g. Schedule for Tasks), listed for a user having the right Edit on the report
        (data.reportschedules || []).forEach(function (s: any) {
            var $item = $("<div>").addClass("output-item");
            var $name = $("<a href='#'>").addClass("webschedule-link").text(s.name).attr("title", s.recurrence + (s.enabled ? "" : " - " + SWIUtil.tr2("Disabled")));
            if (!s.enabled) $name.addClass("text-muted");
            $name.on("click", function (e) { e.preventDefault(); Edit(path, s.guid, onChanged, true); });
            $item.append($name);
            $item.append($("<span>").addClass("output-type-badge output-type-schedule").text(s.istasks ? SWIUtil.tr2("Tasks") : s.outputname).attr("title", SWIUtil.tr2("Schedule of the report")));
            $panel.append($item);
        });
        if (!data.canschedule) return;
        (data.webschedules || []).forEach(function (s: any) {
            var $item = $("<div>").addClass("output-item");
            //not 'output-name': its click handler executes a view or an output
            var $name = $("<a href='#'>").addClass("webschedule-link").text(s.name).attr("title", s.recurrence + (s.enabled ? "" : " - " + SWIUtil.tr2("Disabled")));
            if (!s.enabled) $name.addClass("text-muted");
            $name.on("click", function (e) { e.preventDefault(); Edit(path, s.guid, onChanged); });
            $item.append($name);
            $item.append($("<span>").addClass("output-type-badge output-type-schedule").html(SWIUtil.tr("Schedule")));
            var $execute = $("<button type='button' class='btn btn-secondary btn-table'>").attr("title", SWIUtil.tr2("Execute now")).append($("<span class='fa-solid fa-play'></span>"));
            $execute.on("click", function () {
                $outputPanel.hide();
                _gateway.ExecuteWebSchedule(path, s.guid);
            });
            $item.append($execute);
            $panel.append($item);
        });
        var $new = $("<div>").addClass("output-item");
        //The label can be set by the Schedule Check Script of the server (e.g. 'Create an alert...')
        var $link = $("<a href='#'>").addClass("webschedule-link").append($("<i class='fa-solid fa-clock me-1'></i>")).append(data.schedulelabel ? $("<span>").text(data.schedulelabel) : SWIUtil.tr("New schedule..."));
        $link.on("click", function (e) { e.preventDefault(); Edit(path, "", onChanged); });
        $new.append($link);
        $panel.append($new);
    }

    /** Shows the 'My schedules' button if the user can schedule reports or has schedules */
    export function Init(profile: any) {
        SWIUtil.ShowHideControl($("#webschedules-nav-item"), profile.webschedules);
        $("#webschedules-nav-item").unbind("click").on("click", function () {
            SWIUtil.CollapseNavbar();
            ShowList();
        });
    }
}
