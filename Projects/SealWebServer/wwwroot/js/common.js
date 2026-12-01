//Globals
var _executionTimer = null;
var _refreshTimer = null;
var _prevScrollpos = window.pageYOffset;
var _inExecution = false;
var _popupNavMenuTimeout = -1;
var _iconExecuting = true;

//Restrictions
function restrictionSelectChange(source) {
    var group = $(source).closest(".restrictions_group").parent();

    var idSelect = "#" + $(source).attr('id');

    if ($(source).attr('opid') != null) {
        idSelect = "#" + $(source).attr('opid');
    }
    if ($(source).attr('id') == null && $(source).attr('opid') !== null) return;
    if ($(idSelect).val() == null) return;

    var idValue = idSelect.replace("Operator", "Value");
    var value1 = group.find(idValue + "_1");
    if (value1.length == 0) {
        idValue = idSelect.replace("Operator", "Option_Value");
        value1 = group.find(idValue);
    }
    var value2 = group.find(idValue + "_2");
    var value3 = group.find(idValue + "_3");
    var value4 = group.find(idValue + "_4");

    var op = group.find(idSelect).val();
    if (op) {
        op = op.toLowerCase();
        var display1 = "inline", display2 = "inline", display3 = "inline", display4 = "inline";
        if (op == 'isnull' || op == 'isnotnull' || op == 'isempty' || op == 'isnotempty') {
            display1 = "none", display2 = "none"; display3 = "none"; display4 = "none";
        }
        else if (op == 'greater' || op == 'greaterequal' || op == 'smaller' || op == 'smallerequal') {
            display2 = "none"; display3 = "none"; display4 = "none";
        }
        else if (op == 'between' || op == 'notbetween') {
            display3 = "none"; display4 = "none";
        }
        else {
            if (value3.val() == "" && value4.val() == "") display4 = "none";
            if (value2.val() == "" && display4 == "none") display3 = "none";
            if (value1.val() == "" && display3 == "none" && display4 == "none") display2 = "none";
        }

        if (value1.parent().hasClass("date")) { //date
            value1.parent().parent().css("display", display1);
            value2.parent().parent().css("display", display2);
            value3.parent().parent().css("display", display3);
            value4.parent().parent().css("display", display4);
        }
        else if (value1.hasClass("enum")) { //enum, select picker
            value1.selectpicker(display1 == "none" ? "hide" : "show");
        }
        else if (value1.hasClass("btn-group")) { //enum, buttons
            value1.css("display", display1 == "none" ? "none" : "inline-block");
        }
        else { //numeric or text
            value1.css("display", display1);
            value2.css("display", display2);
            value3.css("display", display3);
            value4.css("display", display4);
        }
    }
}

function executeFromTrigger(source /* trigger from a control */, form /* trigger from button */, button /* trigger from button */) {
    if (_inExecution) return;

    var container = null;
    var action = "ActionExecuteFromTrigger";
    if (source) container = source.closest(".restrictions_group");
    if (container && container.hasClass("main_restriction")) { //Trigger from a restriction in main panel
        executeReport();
    }
    else {
        if (container) form = container.closest("form");
        var target = form.attr("target_window").replace("<view_id>", form.attr("id"));
        if (_urlPrefix !== "") {
            if (target) {
                form.attr("action", _urlPrefix + "ActionExecuteFromTriggerNewWindow");
                form.attr("target", target);
                form.submit();
                return;
            }
            else {
                _inExecution = true;
                form.addClass("disabled");
                if (button) button.removeClass("btn-success").addClass("btn-warning");
                if (container) {
                    container.addClass("disabled");
                    container.children(".spinning").css("display", "inline");
                }
                $.post(_urlPrefix + action, form.serialize() + "&execution_guid=" + form.attr("execguid") + "&form_id=" + form.attr("id"))
                    .done(function (data) {
                        //Update each view involved
                        data.forEach(function (value) {
                            var viewId = "#" + $(value).attr("id");
                            $(viewId).html($(value).html());
                            initRestrictions(viewId);
                            initWidgetsRestrictions();
                        });
                        form.removeClass("disabled");
                        if (button) button.removeClass("btn-warning").addClass("btn-success");
                        if (container) {
                            container.removeClass("disabled");
                            container.children(".spinning").css("display", "none");
                        }
                        _inExecution = false;
                    });
            }
        }
        else {
            if (target) alert('Execution in an new Window is not supported from the Report Designer');
            else {
                window.chrome.webview.hostObjects.sync.dotnet.ExecuteFromTrigger(form.attr("id"), form.serialize());
            }
        }
    }
}

function initRestrictions(parent) {
    if (!parent) parent = "";
    else parent += " ";

    //operator change
    $(parent + ".form-control").change(function () {
        restrictionSelectChange(this);
    }).change();

    $(parent + ".form-control").keyup(function () {
        restrictionSelectChange(this);
    });

    //Select Picker: build the operator picker exactly once. Calling selectpicker('refresh') on a
    //not-yet-initialised <select> makes bootstrap-select 1.14-beta3 run buildData() twice (constructor
    //+ refresh), which appends to its model and doubles the rendered button text (e.g.
    //"Category EqualsCategory Equals"). Destroy any prior instance, then initialise once.
    var $operatorSelect = $(parent + ".operator_select");
    $operatorSelect.selectpicker('destroy');
    $operatorSelect.selectpicker();

    processInitDateTimePicker(parent);
    //Flatpickr fires a native "change" event on the input, handled by the .form-control change binding above.

    //trigger enum from select
    $(parent + ".enum").unbind('changed.bs.select').on('changed.bs.select', function (e) {
        if ($(this).attr("id")) {
            if ($(this).hasClass("trigger_enum")) {
                executeFromTrigger($(this));
            }
            else {
                var action = "ActionUpdateEnumValues";
                var form = $(this).closest("form");

                //send current values
                var id = $(this).attr("id");
                var ids = "";
                $("#" + id + " option:selected").each(function () {
                    ids += $(this).val() + "\n";
                });
                if (_urlPrefix !== "") {
                    $.post(_urlPrefix + action, { execution_guid: form.attr("execguid"), id: id, values: ids })
                        .done(function (data) {
                        });
                }
                else {
                    window.chrome.webview.hostObjects.sync.dotnet.UpdateEnumValues(id, ids);
                }
            }
        }
    });

    //trigger enum from buttons
    $(parent + "input.trigger_enum").change(function () {
        if ($(this).attr("name")) {
            executeFromTrigger($(this));
        }
    });

    //trigger input: text, date, numeric
    $(parent + "input.trigger," + parent + "textarea.trigger").change(function (e) {
        if ($(this).attr("name")) {
            executeFromTrigger($(this));
        }
    });

    //trigger input numeric: force if empty
    $(parent + ".numeric_input.trigger").blur(function () {
        if ($(this).val() == "" && $(this).attr("name")) {
            executeFromTrigger($(this));
        }
    })
    //trigger input: date picker — Flatpickr fires a native "change" on the input, handled by the input.trigger change binding above.

    //dynamic filter for enums
    $(parent + ".enum_dynamic").unbind("shown.bs.select").on('shown.bs.select', function () {
        if ($(this).attr("id")) {
            $("#id_load").val($(this).attr("id"));

            //A list with dependencies is requested at once: the server builds it if a list it depends on has a value (even with filter characters to type), otherwise the message is shown
            if ($(this).attr("dependencies") == "true") requestEnumData("", false);
            else setEnumMessage($(this).attr("id"));

            var filter = "";
            $(parent + ".bs-searchbox input").unbind("input").on("input", function (evt) {
                var $search = $(evt.target);
                if ($search.val() !== filter) { // search value is changed
                    filter = $search.val();
                    if (filter.length >= $("#" + $("#id_load").val()).attr("filterchars")) { // more than xx characters
                        requestEnumData(filter, true);
                    }
                }
            });
        }
    });

    //Update button for view restrictions
    $(parent + ".update_view_restrictions").unbind("click").on("click", function () {
        var formId = $(this).attr("id").replace("button_", "form_");
        var form = $("#" + formId);
        var button = $(this);
        if (button.attr("full_execution") == "true") executeReport(null, "#" + formId);
        else executeFromTrigger(null, form, button);
        return false;
    });
}

//navigation menu
function showPopupNavMenu(source, content, forChart) {
    var $popup = $('#nav_popupmenu');
    if (!$popup.length) {
        $popup = $("<ul id='nav_popupmenu' class='dropdown-menu' role='menu'/>");
        $("body").append($popup);
        $popup
            .mouseenter(function () {
                $popup.show();
            })
            .mouseleave(function () {
                $popup.hide();
            });
    }

    $popup.html(content);
    $('#nav_popupmenu li,#nav_popupmenu span').unbind("click").on("click", function (e) {
        var nav = $(this).attr("nav");
        var newWindow = $(this).attr("nw");
        var target = (newWindow == "True" ? "_blank" : "");
        if (!nav) { //Navigation on the second link
            e.stopPropagation();
            nav = $(this).closest("li").attr("nav");
            newWindow = $(this).closest("li").attr("nw");
            target = (newWindow != "True" ? "_blank" : "");
        }

        executeReportNavigation(nav, target);
        $popup.hide();
    });

    var scrollLeft = document.body.scrollLeft + document.documentElement.scrollLeft;
    var scrollTop = document.body.scrollTop + document.documentElement.scrollTop;
    var posLeft = forChart ? source.clientX + scrollLeft : source.offset().left;
    var posTop = forChart ? source.clientY + scrollTop : source.offset().top + source.height() + 1;
    if (!forChart && source.height() > 30) posTop -= (source.height() - 30);
    posLeft += Math.min(0, window.innerWidth + scrollLeft - $popup.width() - posLeft);
    posTop += Math.min(0, window.innerHeight + scrollTop - $popup.height() - posTop - 50);
    if ($(source).hasClass("text-right")) posLeft += source.width() - 120;
    $popup
        .show()
        .css({
            position: "absolute",
            left: posLeft,
            top: posTop,
            opacity: 1
        });

    if (_popupNavMenuTimeout != -1) clearTimeout(_popupNavMenuTimeout);
    _popupNavMenuTimeout = setTimeout(function () { $popup.hide(); }, 4000);
}

//navigation initialization 
function initNavCells(parentSelector) {
    //th: page values of the Model Detail view
    var selector = "td:not([navigation='']),th[navigation]:not([navigation=''])";
    if (parentSelector) selector = parentSelector + " td:not([navigation=''])," + parentSelector + " th[navigation]:not([navigation=''])";
    //handlers replaced, not added: the function is called by mainInit for every report shown and by each data table
    $(selector)
        .off("mouseenter.navcell mouseleave.navcell")
        .on("mouseenter.navcell", function (e) {
            var nav = $(this).attr("navigation");
            if (nav) {
                showPopupNavMenu($(this), nav, false);
            }
        })
        .on("mouseleave.navcell", function () {
            $("#nav_popupmenu").hide();
        });
}

//data tables, server pagination
async function getTableData(datatable, guid, viewid, pageid, data, callback, settings) {
    var action = "ActionGetTableData";

    try {
        var params = data.draw + "§" + (data.order && data.order.length > 0 ? data.order[0].column + "," + data.order[0].dir : "") + "§" + (data.search.value ? data.search.value.replace(/</g, "&lt;").replace(/>/g, "&gt;") : "") + "§" + data.length + "§" + data.start;
        if (_urlPrefix != "") {
            $.post(_urlPrefix + action, { execution_guid: guid, viewid: viewid, pageid: pageid, parameters: params })
                .done(function (data) {
                    var json;
                    try {
                        json = jQuery.parseJSON(data);
                    }
                    catch (ex) {
                        //Not JSON: message of the server (e.g. the report is not in the session anymore after a session lost) or the redirection to the login page (its script is executed by jQuery)
                        if (typeof data === "string" && data) $(datatable[0]).html(data);
                        else datatable[0].innerHTML = "Error loading data..." + "<br>" + ex.message;
                        return;
                    }
                    try {
                        callback(json);
                        initNavCells("[viewid='" + viewid + "']");
                    }
                    catch (ex) {
                        datatable[0].innerHTML = "Error loading data..." + "<br>" + ex.message;
                    }
                });
        }
        else {
            var tableData = window.chrome.webview.hostObjects.sync.dotnet.GetTableData(guid, viewid, pageid, params);
            var json = jQuery.parseJSON(tableData);
            callback(json);
            initNavCells();
        }
    }
    catch (ex2) {
        datatable[0].innerHTML = "Error loading data..." + "<br>" + ex2.message;
    }
}

//Enum select picker
function requestEnumData(filter, forceNoMessage) {
    var result;
    var action = "ActionGetEnumValues";
    var enumId = $("#id_load").val();
    if (_urlPrefix != "") {
        $.post(_urlPrefix + action, { execution_guid: _executionGUID, enum_id: enumId, filter: filter })
            .done(function (data) {
                result = jQuery.parseJSON(data);
                fillEnumSelect(result, forceNoMessage || result.length > 0);
            });
    }
    else {
        result = JSON.parse(window.chrome.webview.hostObjects.sync.dotnet.GetEnumValues(enumId, filter));
        fillEnumSelect(result, forceNoMessage || result.length > 0);
    }
    return result;
}


// Collapse the navbar menu (mobile mode)
function collapseNavbar() {
    const navbarCollapse = document.getElementById('navbarCollapse');
    if (navbarCollapse && navbarCollapse.classList.contains('show')) bootstrap.Collapse.getOrCreateInstance(navbarCollapse).hide();
}

// Show Hide Navbar
function showHideNavbar() {
    const currentScrollPos = window.pageYOffset;
    if (_prevScrollpos > currentScrollPos) {
        $('#bar_top').fadeIn();
        $("#bar_top").css("top", 0);
    }
    else if (currentScrollPos > 0) {
        $('#bar_top').fadeOut();
        $("#bar_top").css("top", -1 * $("#bar_top").height());
    }
    _prevScrollpos = currentScrollPos;
}


//Content of a report replaced (execution in the current window of the Web Report Server, navigation): the DataTables
//of the replaced content are destroyed first (instance with its rows, window handlers of FixedHeader and Responsive),
//so are the ones whose table is not in the document anymore. DataTables keeps an instance until destroy() is called.
function destroyDataTables(parent) {
    if (typeof $ === "undefined" || !$.fn.dataTable) return;
    var parentNode = parent ? $(parent)[0] : null;
    $.each($.fn.dataTable.tables(), function (i, table) {
        if (!document.body.contains(table) || (parentNode && parentNode.contains(table))) {
            try { new $.fn.dataTable.Api(table).destroy(true); } catch (e) { }
        }
    });
}

function setReportContent(selector, html) {
    destroyDataTables(selector);
    $(selector).html(html);
}

//Execution in the current window: before another report replaces the one shown, its polling and its refresh are stopped,
//and the answers still expected for it are ignored (they check that the execution GUID did not change)
function resetReportExecution() {
    if (_executionTimer) clearTimeout(_executionTimer);
    if (_refreshTimer) clearInterval(_refreshTimer);
    _executionTimer = null;
    _refreshTimer = null;
    _inExecution = false;
    window._executionGUID = null;
    destroyDataTables("#report-body");
}

//next refresh of the execution, planned when the previous one is done: no overlapping requests (an older answer could overwrite newer messages)
function scheduleExecuteTimer() {
    //a single polling loop: a timer still planned is replaced
    if (_executionTimer) clearTimeout(_executionTimer);
    _executionTimer = setTimeout(function () { executeTimer(); }, 1200);
}

function executeTimer() {
    if (_executionTimer != null) {
        var $messages = $("#execution_messages");
        var $form = $("#header_form");
        //execution followed by this request: if another report replaced it meanwhile (execution in the current window),
        //the answer is ignored and the polling stops. Otherwise a second loop would follow the new report and its result
        //would be injected twice (DataTables 'Cannot reinitialise DataTable').
        var guid = _executionGUID;
        $form.attr("action", _urlPrefix + "ActionRefreshReport");
        if (_urlPrefix != "") {
            var next = true;
            $.post(_urlPrefix + "ActionRefreshReport", { execution_guid: guid })
                .done(function (data) {
                    if (guid !== _executionGUID) {
                        next = false;
                        return;
                    }
                    if (data.result_ready) {
                        next = false;
                        if (guid != null) {
                            if (_reportStandalone) {
                                $form.attr("action", _urlPrefix + "Result");
                                $form.submit();
                            }
                            else {
                                //Execution from the menu
                                $.post(_urlPrefix + "Result", { execution_guid: guid })
                                    .done(function (data) {
                                        if (guid !== _executionGUID) return;
                                        setReportContent("#report-body", data);
                                        processReportExecuted();
                                    });
                            }
                        }
                    }
                    else if (data.progression_message != null) {
                        $("#favicon").attr("href", _urlPrefix + "img/faviconWebServer" + (_iconExecuting ? "2" : "") + ".ico");
                        _iconExecuting = !_iconExecuting;
                        setProgressBarMessage("#progress_bar", data.progression, data.progression_message, "bg-success");
                        setProgressBarMessage("#progress_bar_tasks", data.progression_tasks, data.progression_tasks_message, "bg-primary");
                        setProgressBarMessage("#progress_bar_models", data.progression_models, data.progression_models_message, "bg-info");
                        if (data.execution_messages != null && $messages.length) {
                            $messages.removeClass('d-none');
                            //unchanged messages: nothing to render nor to scroll
                            if ($messages.data("raw_messages") !== data.execution_messages) {
                                $messages.data("raw_messages", data.execution_messages);
                                $messages.html(data.execution_messages);
                                scrollMessages(_printLayout);
                            }
                        }
                    }
                    else if (data.error != null) {
                        setProgressBarMessage("#progress_bar", 100, data.error, "bg-danger");
                        next = false;
                        $("#execute_button").css("display", "none");
                    }
                })
                .always(function () {
                    //not if the execution is finished or the report body has been replaced (timer reset, other execution GUID)
                    if (next && _executionTimer != null && guid === _executionGUID) scheduleExecuteTimer();
                });
        }
        else {
            window.chrome.webview.hostObjects.sync.dotnet.RefreshReport();
            $messages.removeClass('d-none');
            if (_executionTimer != null) scheduleExecuteTimer();
        }
    }
}

function executeReportNavigation(nav, target) {
    //check execution triggers
    if (_inExecution) return;

    var form = $("#header_form");
    if (nav != null && nav.startsWith("HL:")) { //Hyperlink
        window.open(nav.replace("HL:", ""), ', ');
        return;
    }

    if (nav != null && nav.startsWith("RE:")) { //Report execution
        if (_urlPrefix == "") alert('Execution in an new Window is not supported from the Report Designer');
        else {
            postForm(_urlPrefix + "SWExecuteReport",
                "_blank",
                { path: nav.replace("RE:", "") }
            );
        }
        return;
    }


    $("#navigation_id").val(nav);
    $("#navigation_target").val(target);

    if (nav != null && target) { //Navigation to other window
        form.attr("target", target);
        form.attr("action", _urlPrefix + "ActionNavigate");
        form.submit();
        return;
    }

    if (nav != null && nav.startsWith("FD:")) { //File download
        if (_urlPrefix != "") {
            form.attr("action", _urlPrefix + "ActionNavigate");
            form.submit();
        }
        else {
            window.chrome.webview.hostObjects.sync.dotnet.Navigate($("#navigation_id").val(), $("#navigation_parameters").val());
        }
        return;
    }
    executeReport(nav);
}

function executeReport(nav, formName) {
    //check execution triggers
    if (_inExecution) return;

    if (!formName) formName = "#header_form";
    var form = $(formName);
    _inExecution = true;
    if (_refreshTimer) clearInterval(_refreshTimer);

    var url = "";
    if (_executionTimer == null) {
        $("#information_div").html("");

        var messages = $("#execution_messages");
        if (messages.length) {
            messages.addClass('d-none');
            messages.html("");
            messages.removeData("raw_messages");
        }

        processInitProgressBar();

        url = _urlPrefix + (nav == null ? "ActionExecuteReport" : "ActionNavigate");
        if (nav == null || _urlPrefix == "") scheduleExecuteTimer();
    }
    else {
        url = _urlPrefix + "ActionCancelReport";
    }

    form.attr("target", "");
    if (_urlPrefix != "") {
        var guid = _executionGUID;
        $.post(url, form.serialize()).done(function (data) {
            //not if another report replaced this one meanwhile (execution in the current window)
            if (nav != null && guid === _executionGUID) {
                setReportContent(_reportStandalone ? 'body' : '#report-body', data);
            }
        });
    }
    else {
        if (url == _urlPrefix + "ActionCancelReport") window.chrome.webview.hostObjects.sync.dotnet.CancelReport();
        else if (url == _urlPrefix + "ActionNavigate") window.chrome.webview.hostObjects.sync.dotnet.Navigate($("#navigation_id").val(), $("#navigation_parameters").val());
        else window.chrome.webview.hostObjects.sync.dotnet.ExecuteReport(form.serialize());
    }
    //spinner
    if ($("#nav_button").children().length == 0) $("#nav_button").append($("<span class='spinner-border spinner-border-sm ms-2 align-middle' role='status' aria-hidden='true' style='opacity:.6'></span>"));
    //disable controls during execution
    $('#restrictions_div').addClass("disabled");
    $('.view').css("display", "none");
    $("#nav_button").attr("disabled", "disabled");

    if (!_printLayout) setMessageHeight();

    processShowMsgDuringExec();
}

//Reset the prompted restrictions to their initial values and re-render the restrictions panel
function resetRestrictions() {
    if ($("#restrictions_div").hasClass("disabled")) return; //report is executing
    if (_urlPrefix != "") {
        $.post(_urlPrefix + "ActionResetRestrictions", { execution_guid: _executionGUID })
            .done(function (data) {
                replaceRestrictions(data);
            });
    }
    else {
        replaceRestrictions(window.chrome.webview.hostObjects.sync.dotnet.ResetRestrictions(_executionGUID));
    }
}

function saveScheduleRestrictions() {
    if ($("#restrictions_div").hasClass("disabled")) return; //report is executing
    $.post(_urlPrefix + "ActionSaveWebScheduleRestrictions", $("#header_form").serialize())
        .done(function (data) {
            //panel re-rendered with the validation errors
            if (data.restrictions) replaceRestrictions(data.restrictions);
            showScheduleMessage(data.error ? "alert-danger" : "alert-success", $("<div/>").html(data.error ? data.error : data.message).text());
        });
}

function showScheduleMessage(alertClass, text) {
    $("#schedule_message").remove();
    var $alert = $("<div id='schedule_message' class='alert alert-dismissible m-2 " + alertClass + "' role='alert'>").text(text);
    $alert.append($("<button type='button' class='btn-close' data-bs-dismiss='alert'>"));
    $("#restrictions_div").addClass("show").prepend($alert);
}

function replaceRestrictions(html) {
    if (!html || html.indexOf("header_form") < 0) return;
    $("#restrictions_div .operator_select, #restrictions_div .enum").selectpicker('destroy');
    $("#header_form").replaceWith(html);
    initRestrictions("#restrictions_div");
    initWidgetsRestrictions("#restrictions_div");
    $("#restrictions_div input").unbind("keydown").on("keydown", function (event) {
        if (event.keyCode == 13 && !$(this).hasClass("trigger")) $("#execute_button").focus();
    });
}

function mainInit() {
    //timers of the content replaced (execution in the current window): stopped, not only forgotten
    if (_executionTimer) clearTimeout(_executionTimer);
    if (_refreshTimer) clearInterval(_refreshTimer);
    _executionTimer = null;
    _refreshTimer = null;
    _prevScrollpos = window.pageYOffset;
    _inExecution = false;
    _popupNavMenuTimeout = -1;

    //force execute
    $("input").unbind("keydown").on("keydown", function (event) {
        if (event.keyCode == 13 && !$(this).hasClass("trigger")) $("#execute_button").focus();
    });

    $("#execute_button").unbind("click").on("click", function () {
        //Collapse navbar
        collapseNavbar();
        _inExecution = false;
        executeReport();
    });

    //web schedule: save the values of the restrictions panel for the schedule, no execution
    $("#save_schedule_restrictions_button").unbind("click").on("click", function () {
        collapseNavbar();
        saveScheduleRestrictions();
    });

    //reset restrictions button: restore the initial values of the prompted restrictions, no execution
    $("#reset_restrictions_button").unbind("click").on("click", function () {
        collapseNavbar();
        resetRestrictions();
    });

    //set a toggle button title (Show.../Hide...) according to its visible state
    function setToggleTitle(selector, shown) {
        var $btn = $(selector);
        if ($btn.length && $btn.attr("data-show-title")) {
            $btn.attr("title", shown ? $btn.attr("data-hide-title") : $btn.attr("data-show-title"));
        }
    }

    //Guest: the profile is not saved, the state of the guide chosen with the Guide button is kept in the browser
    var $guideDiv = $("#guide_div");
    var guideStorageKey = $guideDiv.length && $guideDiv.attr("data-guest") === "true" && $guideDiv.attr("data-report-guid") ? "seal_guide_" + $guideDiv.attr("data-report-guid") : null;
    if (guideStorageKey && !$guideDiv.data("stateApplied")) {
        $guideDiv.data("stateApplied", true);
        var storedGuide = null;
        try { storedGuide = localStorage.getItem(guideStorageKey); } catch (e) { }
        if (storedGuide === "true" || storedGuide === "false") {
            var storedShow = storedGuide === "true";
            if (storedShow != $guideDiv.hasClass("show")) {
                //no animation: the report is just displayed
                $guideDiv.toggleClass("show", storedShow);
                $("#guide_button").toggleClass("active");
                if (_generateHTMLDisplay) processSubmitViewParameter("show_guide", storedShow);
            }
        }
    }

    //initial titles reflect the current visibility of the related panels
    setToggleTitle("#restrictions_button", $("#restrictions_div").hasClass("show"));
    setToggleTitle("#guide_button", $("#guide_div").hasClass("show"));

    //restriction button
    $("#restrictions_button").unbind("click").on("click", function () {
        var showRestriction = !$("#restrictions_div").hasClass("show");
        var hasContentDiv = $("#content_div").length > 0;
        setToggleTitle("#restrictions_button", showRestriction);
        if (_generateHTMLDisplay) processSubmitViewParameter("restriction_button", showRestriction);

        if (hasContentDiv) {
            setTimeout(function () {
                bootstrap.Collapse.getOrCreateInstance(document.getElementById('restrictions_div')).toggle();
                $("#restrictions_button").toggleClass("active");
            }, showRestriction ? 400 : 10);

            setTimeout(function () {
                $("#content_div").removeClass();
                if (!showRestriction) {
                    $("#content_div").addClass("col-md-12");
                }
                else {
                    $("#content_div").addClass($("#content_div").attr("classori"));
                }
            }, showRestriction ? 10 : 400);
        }
        else {
            bootstrap.Collapse.getOrCreateInstance(document.getElementById('restrictions_div')).toggle();
            $("#restrictions_button").toggleClass("active");
        }
    });

    //guide button (animated show/hide, same behaviour as the restriction button)
    $("#guide_button").unbind("click").on("click", function () {
        var showGuide = !$("#guide_div").hasClass("show");
        if (_generateHTMLDisplay) processSubmitViewParameter("show_guide", showGuide);
        if (guideStorageKey) {
            try { localStorage.setItem(guideStorageKey, showGuide ? "true" : "false"); } catch (e) { }
        }
        bootstrap.Collapse.getOrCreateInstance(document.getElementById('guide_div')).toggle();
        $("#guide_button").toggleClass("active");
        setToggleTitle("#guide_button", showGuide);
    });

    //widget title
    $(".widget-title").unbind("click").on("click", function () {
        if (_urlPrefix == "") alert('Execution in an new Window is not supported from the Report Designer');
        else {
            postForm(_urlPrefix + "SWExecuteReport",
                "_blank",
                { path: $(this).attr("path"), viewGUID: $(this).attr("viewGUID") }
            );
        }
    });

    //print layout
    if (_printLayout) {
        $("#bar_top").removeClass("fixed-top");
        $("#report_body_container").css("padding-top", "0px");
    }

    //tabs buttons
    $(".sr_tab").unbind("click").on("click", function () {
        var buttonId = $(this).attr("id");
        if (_generateHTMLDisplay && $("#information_button").css("display") != 'none') {
            processSubmitViewParameter("information_mode", buttonId == "information_button" ? "enabledshown" : "enabled");
        }
        if ($("#message_button").css("display") != 'none') {
            var messageMode = "enabled";
            if (buttonId == "message_button") {
                messageMode = "enabledshown";
                scrollMessages(_printLayout);
            }
            if (_generateHTMLDisplay) processSubmitViewParameter("messages_mode", messageMode);
        }
        redrawDataTables();

        //Collapse navbar
        collapseNavbar();
    });

    //highlight the tab whose pane is shown on initial render (report generated, not only on click)
    $(".sr_tab").each(function () {
        $(this).toggleClass("active", $($(this).attr("href")).hasClass("active"));
    });

    //result links
    $(".result_item").unbind("click").on("click", function () {
        var form = $("#header_form");
        form.attr("target", _urlPrefix != "" ? "_blank" : "");
        form.attr("action", _urlPrefix + $(this).attr("id") + "?format=" + $(this).attr("format"));
        form.submit();
        //Collapse navbar
        collapseNavbar();

        $("#view_result_message").removeClass('d-none');
        setTimeout(function () { $("#view_result_message").addClass('d-none'); }, 4000)
    });

    //navigation
    if (_hasNavigation) {
        $("#nav_button").unbind("mouseenter").on("mouseenter", function () {
            var action = "ActionGetNavigationLinks";
            if (_urlPrefix != "") {
                $.post(_urlPrefix + action, { execution_guid: _executionGUID })
                    .done(function (data) {
                        if (data.links != null && data.links != "") {
                            initNavMenu();
                            $("#nav_menu").html(data.links);
                            if ($("#nav_menu").children().length > 1) {
                                $("#nav_menu li a").unbind("click").on("click", function () {
                                    if (_reportStandalone) {
                                        var $form = $("#header_form");
                                        $("#execution_guid").val($(this).attr("execution_guid"));
                                        $form.attr("action", _urlPrefix + "HtmlResultFile");
                                        $form.submit();
                                    }
                                    else {
                                        //Execution from the menu
                                        _main.toggleFoldersReport(true);
                                        var guid = _executionGUID;
                                        $.post(_urlPrefix + "HtmlResultFile", { execution_guid: $(this).attr("execution_guid") })
                                            .done(function (data) {
                                                if (guid !== _executionGUID) return;
                                                setReportContent("#report-body", data);
                                                processReportExecuted();
                                            });
                                    }
                                });
                                showNavMenu();
                            }
                        }
                    });
            }
            else {
                $("#header_form").attr("action", action);
                initNavMenu();
                $("#nav_menu").html(window.chrome.webview.hostObjects.sync.dotnet.GetNavigationLinks());
                showNavMenu();
            }
        })
            .unbind("mouseleave").on("mouseleave", function () {
                $("#nav_menu").hide();
            });

        $("#nav_badge").removeClass("d-none");
    }
    else {
        $("#nav_badge").addClass("d-none");
    }
    initNavCells();

    if (!_printLayout) {
        initScrollReport();
    }
    initResize(_printLayout);
}

//Information icon of a header (header information style 'icon' or 'icon_notes'): the description is shown in a popover when the header
//is hovered (short delay, devices with a mouse), and kept open on a click, touch or Enter on the icon until a click elsewhere or Escape.
//Listeners in the capture phase: a click on the icon must not sort the column or open the navigation menu of the header.
if (!window._headerInfoInit) {
    window._headerInfoInit = true;
    var getHeaderInfo = function (icon) {
        if (typeof bootstrap === "undefined") return null;
        return bootstrap.Popover.getOrCreateInstance(icon, { trigger: "manual", container: "body", placement: "top", fallbackPlacements: ["bottom", "right", "left"] });
    };
    //Bootstrap 5.3 hides a manual popover at the end of show() once it has been shown and hidden before (internal hover state),
    //or if show() is called while it is shown: a closed popover is disposed and created again, an open one is not shown again
    var showHeaderInfo = function (icon) {
        var p = getHeaderInfo(icon);
        if (!p || (p.tip && p.tip.classList.contains("show"))) return;
        p.dispose();
        p = getHeaderInfo(icon);
        if (p) p.show();
    };
    var hideHeaderInfos = function (except) {
        $(".header_info_icon").each(function () {
            if (this !== except && typeof bootstrap !== "undefined") {
                var p = bootstrap.Popover.getInstance(this);
                if (p) p.hide();
                $(this).removeClass("header_info_pinned");
            }
        });
    };
    var toggleHeaderInfo = function (icon) {
        var p = getHeaderInfo(icon);
        if (!p) return;
        hideHeaderInfos(icon);
        if ($(icon).hasClass("header_info_pinned")) {
            $(icon).removeClass("header_info_pinned");
            p.hide();
        }
        else {
            $(icon).addClass("header_info_pinned");
            showHeaderInfo(icon);
        }
    };
    //Hover of the header (th) having an information icon: popover after a short delay, hidden when the mouse leaves the header
    var _headerInfoHovered = null, _headerInfoTimer = null;
    var canHover = !window.matchMedia || window.matchMedia("(hover: hover)").matches;
    document.addEventListener("mouseover", function (e) {
        if (!canHover || !e.target || !e.target.closest) return;
        //the mouse on the popover keeps it open (it may be shown over the pointer), also on the navigation menu of the header (shown over the bottom of a high header, e.g. a value of a cross tab)
        if (e.target.closest(".popover") || e.target.closest("#nav_popupmenu")) return;
        var th = e.target.closest("th");
        var icon = th ? th.querySelector(".header_info_icon") : null;
        if (icon === _headerInfoHovered) return;
        if (_headerInfoTimer) { clearTimeout(_headerInfoTimer); _headerInfoTimer = null; }
        if (_headerInfoHovered && !$(_headerInfoHovered).hasClass("header_info_pinned")) {
            var previous = getHeaderInfo(_headerInfoHovered);
            if (previous) previous.hide();
        }
        _headerInfoHovered = icon;
        if (icon) {
            _headerInfoTimer = setTimeout(function () {
                _headerInfoTimer = null;
                if (_headerInfoHovered === icon) showHeaderInfo(icon);
            }, 400);
        }
    });
    document.addEventListener("click", function (e) {
        var icon = e.target && e.target.closest ? e.target.closest(".header_info_icon") : null;
        if (icon) {
            e.preventDefault();
            e.stopPropagation();
            toggleHeaderInfo(icon);
        }
        else if (!(e.target && e.target.closest && e.target.closest(".popover"))) {
            hideHeaderInfos(null);
        }
    }, true);
    document.addEventListener("keydown", function (e) {
        var icon = e.target && e.target.closest ? e.target.closest(".header_info_icon") : null;
        if (icon && (e.key === "Enter" || e.key === " ")) {
            e.preventDefault();
            e.stopPropagation();
            toggleHeaderInfo(icon);
        }
        else if (e.key === "Escape") {
            hideHeaderInfos(null);
        }
    }, true);
}
