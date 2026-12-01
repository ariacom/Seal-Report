"use strict";
var SWIUtil;
(function (SWIUtil) {
    // Native Bootstrap 5 helpers. Bootstrap 5 dropped the jQuery plugin API
    // ($.fn.modal/tooltip/dropdown/alert/...); these thin wrappers call the native
    // bootstrap.* API on the underlying DOM element so the calling code stays jQuery-based.
    function bs() { return window.bootstrap; }
    function ShowModal($el) {
        var el = $el.get(0);
        if (el)
            bs().Modal.getOrCreateInstance(el).show();
    }
    SWIUtil.ShowModal = ShowModal;
    function HideModal($el) {
        var el = $el.get(0);
        if (el)
            bs().Modal.getOrCreateInstance(el).hide();
    }
    SWIUtil.HideModal = HideModal;
    function ToggleDropdown($el) {
        var el = $el.get(0);
        if (el)
            bs().Dropdown.getOrCreateInstance(el).toggle();
    }
    SWIUtil.ToggleDropdown = ToggleDropdown;
    function HideTooltip($el) {
        var el = $el.get(0);
        if (!el)
            return;
        var t = bs().Tooltip.getInstance(el);
        if (t)
            t.hide();
    }
    SWIUtil.HideTooltip = HideTooltip;
    function CloseAlerts($els) {
        $els.each(function () { bs().Alert.getOrCreateInstance(this).close(); });
    }
    SWIUtil.CloseAlerts = CloseAlerts;
    // Collapse the navbar menu if it is expanded (mobile mode)
    function CollapseNavbar() {
        var el = document.getElementById('navbar');
        if (el && el.classList.contains('show'))
            bs().Collapse.getOrCreateInstance(el).hide();
    }
    SWIUtil.CollapseNavbar = CollapseNavbar;
    function tr(reference) {
        var result = tra[reference];
        if (!result || result == "")
            result = reference;
        return result;
    }
    SWIUtil.tr = tr;
    function tr2(reference) {
        return $('<div/>').html(tr(reference)).text();
    }
    SWIUtil.tr2 = tr2;
    function GetDirectoryName(path) {
        return path.substring(0, path.lastIndexOf(dirSeparator));
    }
    SWIUtil.GetDirectoryName = GetDirectoryName;
    function ShowMessage(alertClass, message, timeout) {
        setTimeout(function () {
            SWIUtil.HideModal($waitDialog);
            SWIUtil.HideMessages();
            //Contextual Font Awesome 6 icon matching the alert level
            var icon = "fa-circle-info";
            if (alertClass.indexOf("alert-success") >= 0)
                icon = "fa-circle-check";
            else if (alertClass.indexOf("alert-danger") >= 0)
                icon = "fa-circle-exclamation";
            else if (alertClass.indexOf("alert-warning") >= 0)
                icon = "fa-triangle-exclamation";
            var $alert = $("<div class='alert sr-alert " + alertClass + "' role='alert'>"
                + "<span class='sr-alert-icon fa-solid " + icon + "'></span>"
                + "<p class='sr-alert-text'>" + message + "</p>"
                + "<button type='button' class='sr-alert-close' aria-label='close'><span class='fa-solid fa-xmark'></span></button>"
                + "</div>");
            $alert.find(".sr-alert-close").on("click", function () { SWIUtil.CloseAlerts($alert); });
            $("body").append($alert);
            if (timeout == 0)
                timeout = 15000;
            if (timeout > 0)
                setTimeout(function () { SWIUtil.CloseAlerts($alert); }, timeout);
        }, 200);
    }
    SWIUtil.ShowMessage = ShowMessage;
    function HideMessages() {
        SWIUtil.CloseAlerts($('.sr-alert'));
    }
    SWIUtil.HideMessages = HideMessages;
    function EnableButton(button, enabled) {
        if (button.length > 0 && button[0].type === "button") {
            if (!enabled)
                button.removeClass("active").addClass("disabled");
            else
                button.addClass("active").removeClass("disabled");
        }
        else {
            if (!enabled)
                button.prop('disabled', 'true').addClass("disabled").removeClass("active");
            else
                button.removeAttr('disabled').removeProp('disabled').removeClass("disabled").addClass("active");
        }
    }
    SWIUtil.EnableButton = EnableButton;
    function IsEnabled(control) {
        return !(control.attr('disabled') || control.prop('disabled'));
    }
    SWIUtil.IsEnabled = IsEnabled;
    //Returns the text of an HTML encoded string (e.g. an error message of the server) without interpreting it as HTML:
    //the document of DOMParser is inert (no script executed, no image loaded), unlike $("<div/>").html(text) that runs the 'onerror' of an image
    function HtmlDecode(text) {
        if (!text)
            return "";
        return new DOMParser().parseFromString(text, "text/html").documentElement.textContent || "";
    }
    SWIUtil.HtmlDecode = HtmlDecode;
    function ShowHideControl(control, show) {
        //d-none is required to override display utility classes (d-flex, d-block...) that use !important and defeat the inline style set by toggle()
        //force a real boolean: with undefined/null (e.g. '_main._folder && ...'), jQuery toggle() flips the current state instead of hiding,
        //and leaves an inline 'display: block' that later breaks inline-block controls (light buttons)
        const visible = !!show;
        control.toggleClass("d-none", !visible);
        control.toggle(visible);
    }
    SWIUtil.ShowHideControl = ShowHideControl;
    function GetOption(val, text, valSelected) {
        var $result = $("<option>").attr("value", val).html(text ? text : val);
        if (val == valSelected)
            $result.attr("selected", "true");
        return $result;
    }
    SWIUtil.GetOption = GetOption;
    function IsMobile() {
        return window.innerWidth < 768;
    }
    SWIUtil.IsMobile = IsMobile;
    function StartSpinning() {
        //own 'spinning' class: FA6's fa-spin is frozen by its prefers-reduced-motion rule
        //no inline display here: the link is a flex box (seal.css "#bar_top .navbar-nav .nav-link"),
        //which is already transformable and keeps the icon vertically centered like its neighbors
        $("#refresh-nav-item").addClass("spinning");
    }
    SWIUtil.StartSpinning = StartSpinning;
    function StopSpinning() {
        $("#refresh-nav-item").removeClass("spinning");
        //clear any inline display (legacy "block") so the stylesheet flex centering applies again
        $("#refresh-nav-item").css("display", "");
    }
    SWIUtil.StopSpinning = StopSpinning;
    function GatewayCallbackHandler(data, callback, errorcb) {
        if (!data.error) {
            if (callback)
                callback(data);
        }
        else {
            if (errorcb)
                errorcb(data);
            else {
                SWIUtil.ShowMessage("alert-danger", data.error, 0);
                if (!data.authenticated) {
                    location.reload();
                }
            }
        }
    }
    SWIUtil.GatewayCallbackHandler = GatewayCallbackHandler;
    function GatewayFailure(xhr, status, error) {
        SWIUtil.ShowMessage("alert-danger", error + ". " + _errorServer, 0);
    }
    SWIUtil.GatewayFailure = GatewayFailure;
    //Static functions
    function InitSpinning() {
        $(document).ajaxStart(function () {
            SWIUtil.StartSpinning();
        });
        $(document).ajaxStop(function () {
            SWIUtil.StopSpinning();
        });
    }
    SWIUtil.InitSpinning = InitSpinning;
    function InitVersion() {
        _gateway.GetVersions(function (data) {
            var title = SWIUtil.tr2(SWIUtil.tr("Version") + " : " + data.SRVersion + "\n");
            title += data.Info;
            if (data.SRAdditionalVersion)
                title += data.SRAdditionalVersion + "\n";
            $("#brand-id").attr("title", title);
            $("#footer-version").text(data.SWIVersion);
        });
    }
    SWIUtil.InitVersion = InitVersion;
    function addReportMenu(main, parent, value) {
        let aref = $("<a href='#'>").addClass('menu-report').attr('path', value.path).attr('viewGUID', value.viewGUID).attr('outputGUID', value.outputGUID).html(value.name);
        if (main && main._reportIcon !== null)
            aref.append($("<span class='external-navigation " + main._reportIcon + "'></span>"));
        aref.addClass(value.classes);
        parent.append($("<li class='menu-reports'>").append(aref));
    }
    SWIUtil.addReportMenu = addReportMenu;
    // Styled Favorites/Recents row (mirrors the AI chat dropdown look): a clickable
    // report link plus hover-revealed action buttons (favorite toggle, remove from recents).
    function addFavRecentMenu(main, parent, value, isFavorite) {
        const li = $("<li class='menu-reports menu-fav-item'>");
        const aref = $("<a href='#'>").addClass('menu-report menu-fav-link').attr('path', value.path).attr('viewGUID', value.viewGUID).attr('outputGUID', value.outputGUID).html(value.name);
        if (main && main._reportIcon !== null)
            aref.append($("<span class='external-navigation " + main._reportIcon + "'></span>"));
        aref.addClass(value.classes);
        li.append(aref);
        const actions = $("<span class='menu-fav-actions'>");
        //No favorites for a guest: his profile lives only in the session
        const guest = typeof _main !== "undefined" && _main && _main._profile && _main._profile.guest;
        if (!guest) {
            const starBtn = $("<button type='button' class='menu-fav-btn menu-fav-star'>")
                .attr('path', value.path)
                .attr('title', isFavorite ? SWIUtil.tr2("Remove from favorites") : SWIUtil.tr2("Mark as favorite"))
                .html(isFavorite ? "<i class='fas fa-star'></i>" : "<i class='far fa-star'></i>");
            actions.append(starBtn);
        }
        if (isFavorite) {
            const renameBtn = $("<button type='button' class='menu-fav-btn menu-fav-rename'>")
                .attr('path', value.path)
                .attr('title', SWIUtil.tr2("Rename"))
                .html("<i class='fa fa-pencil'></i>");
            actions.append(renameBtn);
        }
        if (!isFavorite) {
            const removeBtn = $("<button type='button' class='menu-fav-btn menu-fav-remove'>")
                .attr('path', value.path)
                .attr('title', SWIUtil.tr2("Remove from recents"))
                .html("<i class='fa fa-trash'></i>");
            actions.append(removeBtn);
        }
        li.append(actions);
        parent.append(li);
    }
    SWIUtil.addFavRecentMenu = addFavRecentMenu;
    function initMenu(main, parent, items) {
        items.forEach(function (value) {
            if (value.path) {
                SWIUtil.addReportMenu(main, parent, value);
            }
            else {
                const li = $("<li class='menu-reports dropdown dropdown-submenu'>");
                const label = $("<a href='#' class='dropdown-toggle' data-bs-toggle='dropdown'>").html(value.name);
                li.append(label);
                parent.append(li);
                li.addClass(value.classes);
                const ul = $("<ul class='dropdown-menu'>");
                li.append(ul);
                SWIUtil.initMenu(main, ul, value.items);
            }
        });
    }
    SWIUtil.initMenu = initMenu;
    //Last menu received (favorites and recent reports), proposed as startup report in the profile
    SWIUtil._menu = null;
    function RefreshMenu(main) {
        //Menu
        _gateway.GetRootMenu(function (menu) {
            SWIUtil._menu = menu;
            if (menu.favorites.length != 0 || menu.recentreports.length != 0)
                $("#menu-main-button").removeClass("disabled");
            else
                $("#menu-main-button").addClass("disabled");
            var parent = $("#menu-main");
            parent.children(".menu-reports").remove();
            //Favorites
            if (menu.favorites.length > 0) {
                parent.append($("<li class='menu-fav-label menu-reports'>").html('<i class="fa fa-star"></i><span>' + SWIUtil.tr("Favorites") + '</span>'));
                menu.favorites.forEach(function (value) {
                    SWIUtil.addFavRecentMenu(main, parent, value, true);
                });
            }
            //Recent reports
            if (menu.recentreports.length > 0) {
                parent.append($("<li class='menu-fav-label menu-reports'>").html('<i class="far fa-clock"></i><span>' + SWIUtil.tr("Recents") + '</span>'));
                menu.recentreports.forEach(function (value) {
                    SWIUtil.addFavRecentMenu(main, parent, value, false);
                });
                if (main && main._reportPath != "")
                    parent.append($("<li class='menu-divider-recent-report divider menu-reports'>"));
            }
            if (main) {
                parent.append($("<li class='menu-reports'>").append($("<a id='menu-view-folders' class='menu-view-toggle' href='#'>").html("<i class='fa fa-folder-open'></i><span>" + SWIUtil.tr("View Folders") + "</span>")));
                parent.append($("<li class='menu-reports'>").append($("<a id='menu-view-report' class='menu-view-toggle' href='#'>").html("<i class='fa fa-file-lines'></i><span>" + SWIUtil.tr("View Report") + "</span>")));
            }
            //Toggle report/folders
            $("#menu-view-folders, #menu-view-report, #nav_button").unbind("click").on("click", function () {
                main.toggleFoldersReport(_main._currentView != "report");
            });
            $("#nav_button").unbind("mouseover").on("mouseover", function () {
                if ($("#menu-main").parent().hasClass("open"))
                    SWIUtil.ToggleDropdown($("#menu-main"));
            });
            //Execute reports from menu
            $("a.menu-report").unbind("click").on("click", (event) => {
                const $a = $(event.currentTarget);
                if (main && !_main._newWindow) {
                    SWIUtil.ShowModal($waitDialog);
                    main.executeReportFromMenu($a.attr("path"), $a.attr("viewGUID"), $a.attr("outputGUID"), $a.text());
                }
                else {
                    SWIUtil.executeReport(main, $a.attr("path"), $a.attr("viewGUID"), $a.attr("outputGUID"));
                }
            });
            $("a.menu-report span").unbind("click").on("click", function () {
                const parent = $(this).parent();
                if (!main || !main._newWindow) {
                    SWIUtil.executeReport(main, parent.attr("path"), parent.attr("viewGUID"), parent.attr("outputGUID"));
                }
                else {
                    main.executeReportFromMenu(parent.attr("path"), parent.attr("viewGUID"), parent.attr("outputGUID"), parent.text());
                    SWIUtil.ToggleDropdown($("#menu-main"));
                }
                return false;
            });
            //Favorite toggle from the menu (stopPropagation keeps the dropdown open)
            $("#menu-main .menu-fav-star").unbind("click").on("click", function (event) {
                event.preventDefault();
                event.stopPropagation();
                _gateway.MarkFavorite($(this).attr("path"), function () {
                    SWIUtil.RefreshMenu(main);
                });
                return false;
            });
            //Remove a report from the recents list
            $("#menu-main .menu-fav-remove").unbind("click").on("click", function (event) {
                event.preventDefault();
                event.stopPropagation();
                _gateway.RemoveRecentReport($(this).attr("path"), function () {
                    SWIUtil.RefreshMenu(main);
                });
                return false;
            });
            //Rename a favorite: inline edit of the personal label (the report file is not changed)
            $("#menu-main .menu-fav-rename").unbind("click").on("click", function (event) {
                event.preventDefault();
                event.stopPropagation();
                const path = $(this).attr("path");
                const li = $(this).closest("li.menu-fav-item");
                const link = li.find("a.menu-fav-link");
                if (li.find("input.menu-fav-rename-input").length > 0)
                    return false;
                const currentName = link.contents().filter(function () { return this.nodeType === 3; }).text().trim() || link.text().trim();
                const input = $("<input type='text' class='menu-fav-rename-input'>").attr("maxlength", 60).val(currentName);
                link.hide();
                li.prepend(input);
                input[0].focus();
                input[0].select();
                let done = false;
                function finish(commit) {
                    if (done)
                        return;
                    done = true;
                    const newName = input.val().trim();
                    input.remove();
                    link.show();
                    if (commit && newName && newName !== currentName) {
                        _gateway.RenameFavoriteReport(path, newName, function () {
                            SWIUtil.RefreshMenu(main);
                        });
                    }
                }
                input.on("click", function (e) { e.stopPropagation(); });
                input.on("blur", function () { finish(true); });
                input.on("keydown", function (ev) {
                    if (ev.key === "Enter") {
                        ev.preventDefault();
                        finish(true);
                    }
                    else if (ev.key === "Escape") {
                        ev.preventDefault();
                        finish(false);
                    }
                    ev.stopPropagation();
                });
                return false;
            });
            if (main)
                main.enableControls();
        });
    }
    SWIUtil.RefreshMenu = RefreshMenu;
    function executeReport(main, path, viewGUID, outputGUID) {
        if (main)
            main.executeReport(path, viewGUID, outputGUID);
        else
            _gateway.ExecuteReport(path, viewGUID, outputGUID);
    }
    SWIUtil.executeReport = executeReport;
    /** Fills the MCP access tokens section of the profile dialog */
    function renderMcpTokens(data) {
        var $body = $("#mcp-tokens-table tbody");
        $body.empty();
        SWIUtil.ShowHideControl($("#mcp-tokens-table"), data.tokens.length > 0);
        data.tokens.forEach(function (token) {
            var $revoke = $("<button type='button' class='btn btn-sm btn-outline-danger py-0'><i class='fa fa-trash'></i></button>").attr("title", SWIUtil.tr2("Revoke"));
            $revoke.on("click", function () {
                if (!confirm(SWIUtil.tr2("Revoke this access token? The AI clients using it will no longer be connected.")))
                    return;
                _gateway.RevokeMcpToken(token.id, function (result) {
                    $("#mcp-token-new").addClass("d-none");
                    if (result)
                        renderMcpTokens(result);
                    else
                        $body.empty();
                }, showMcpError);
            });
            var $row = $("<tr>")
                .append($("<td>").text(token.name).toggleClass("text-decoration-line-through text-muted", !token.valid))
                .append($("<td>").text(token.creation))
                .append($("<td>").text(token.expiration))
                .append($("<td>").text(token.lastuse))
                .append($("<td class='text-end'>").append($revoke));
            $body.append($row);
        });
        //OAuth authorizations given to AI clients
        var authorizations = data.authorizations || [];
        SWIUtil.ShowHideControl($("#mcp-connector-title,#mcp-connector-help"), data.oauth);
        SWIUtil.ShowHideControl($("#mcp-authorizations"), data.oauth || authorizations.length > 0);
        SWIUtil.ShowHideControl($("#mcp-authorizations-table"), authorizations.length > 0);
        SWIUtil.ShowHideControl($("#mcp-authorizations-none"), authorizations.length == 0);
        var $authBody = $("#mcp-authorizations-table tbody");
        $authBody.empty();
        authorizations.forEach(function (authorization) {
            var $revoke = $("<button type='button' class='btn btn-sm btn-outline-danger py-0'><i class='fa fa-trash'></i></button>").attr("title", SWIUtil.tr2("Revoke"));
            $revoke.on("click", function () {
                if (!confirm(SWIUtil.tr2("Revoke this authorization? The AI client will no longer be connected.")))
                    return;
                _gateway.RevokeMcpAuthorization(authorization.id, function (result) {
                    if (result)
                        renderMcpTokens(result);
                    else
                        $authBody.empty();
                }, showMcpError);
            });
            $authBody.append($("<tr>")
                .append($("<td>").text(authorization.name).toggleClass("text-decoration-line-through text-muted", !authorization.valid))
                .append($("<td>").text(authorization.agent))
                .append($("<td>").text(authorization.creation))
                .append($("<td>").text(authorization.expiration))
                .append($("<td>").text(authorization.lastuse))
                .append($("<td class='text-end'>").append($revoke)));
        });
        var $days = $("#mcp-token-days");
        $days.empty();
        [30, 90, 365].filter(function (d) { return data.maxdays == 0 || d <= data.maxdays; }).forEach(function (d) {
            $days.append($("<option>").val(d).text(d + " " + SWIUtil.tr2("days")));
        });
        if (data.maxdays > 0 && [30, 90, 365].indexOf(data.maxdays) < 0)
            $days.append($("<option>").val(data.maxdays).text(data.maxdays + " " + SWIUtil.tr2("days")));
        if (data.maxdays == 0)
            $days.append($("<option>").val(0).text(SWIUtil.tr2("No expiration")));
        $days.val($days.find("option[value='90']").length ? "90" : $days.find("option").first().val());
        var $agents = $("#mcp-agents");
        $agents.empty();
        data.agents.forEach(function (agent) {
            $agents.append($("<li>").append($("<span class='fw-semibold'>").text(agent.name + ": ")).append($("<span class='font-monospace user-select-all'>").text(agent.url)));
        });
    }
    function showMcpError(data) {
        $("#mcp-token-error").removeClass("d-none").text(SWIUtil.HtmlDecode(data.error));
        if (!data.authenticated)
            location.reload();
    }
    function initMcpTokens(profile) {
        //Dedicated tab 'MCP access', the tab bar is shown only if the user has MCP agents; the dialog always opens on the general tab
        SWIUtil.ShowHideControl($("#profile-tabs"), profile.hasmcp);
        window.bootstrap.Tab.getOrCreateInstance($("#profile-tab-general-button")[0]).show();
        if (!profile.hasmcp)
            return;
        $("#mcp-token-new,#mcp-token-error").addClass("d-none");
        $("#mcp-token-name").val("");
        _gateway.GetMcpTokens(renderMcpTokens, showMcpError);
        $("#mcp-token-create").unbind("click").on("click", function () {
            $("#mcp-token-error").addClass("d-none");
            _gateway.CreateMcpToken($("#mcp-token-name").val(), parseInt($("#mcp-token-days").val()), function (data) {
                $("#mcp-token-name").val("");
                $("#mcp-token-value").val(data.token);
                $("#mcp-token-new").removeClass("d-none");
                renderMcpTokens(data.list);
            }, showMcpError);
        });
        $("#mcp-token-copy").unbind("click").on("click", function () {
            var text = $("#mcp-token-value").val();
            if (navigator.clipboard && navigator.clipboard.writeText)
                navigator.clipboard.writeText(text);
            else {
                $("#mcp-token-value")[0].select();
                document.execCommand("copy");
            }
        });
    }
    function InitProfile(profile) {
        //A guest has no profile
        SWIUtil.ShowHideControl($("#profile-nav-item"), !profile.guest);
        $("#profile-nav-item").unbind("click").on("click", function () {
            $outputPanel.hide();
            $("#profile-user").val(profile.name);
            $("#profile-groups").val(profile.group.replaceAll(";", "\r"));
            //The password can be changed also without the right to edit the options of the profile
            SWIUtil.ShowHideControl($("#profile-change-password-option"), profile.changepassword);
            //Account links: the server redirects with a ticket signed for the user
            var $accountLinks = $("#profile-account-links").empty();
            var accountLinks = profile.accountlinks || [];
            accountLinks.forEach(function (link) {
                $accountLinks.append($("<a class='btn btn-secondary' target='_blank' rel='noopener'>")
                    .attr("href", _server + "AccountLink?index=" + link.index + "&sessionId=" + encodeURIComponent(profile.sessionId || ""))
                    .text(link.label));
            });
            SWIUtil.ShowHideControl($("#profile-account-links-option"), accountLinks.length > 0);
            SWIUtil.HideModal($waitDialog);
            if (profile.changepassword) {
                $("#profile-change-password").unbind("click").on("click", function (e) {
                    SWIUtil.HideModal($("#profile-dialog"));
                    $("#change-password-error").addClass("d-none").html("");
                    $("#password-change,#password-change1,#password-change2").val("");
                    $("#change-password-form").unbind("submit").on("submit", function (e) {
                        e.preventDefault();
                        _gateway.ChangePassword($("#password-change").val(), $("#password-change1").val(), $("#password-change2").val(), function (data) {
                            SWIUtil.HideModal($("#change-password-modal"));
                            SWIUtil.ShowMessage("alert-success", SWIUtil.tr("Your password has been changed."), 5000);
                        }, function (data) {
                            //Error displayed inside the modal: the global alert would be hidden behind the dialog (z-index 25000)
                            $("#change-password-error").removeClass("d-none").html(data.error);
                            if (!data.authenticated)
                                location.reload();
                        });
                    });
                    SWIUtil.ShowModal($("#change-password-modal"));
                });
            }
            $("#profile-save").unbind("click").on("click", function (e) {
                SWIUtil.HideModal($("#profile-dialog"));
                if (profile.editprofile) {
                    var onstartup = $("#onstartup-select").val();
                    var startupreport = profile.startupreport;
                    if (onstartup.startsWith("r")) {
                        //Report chosen in the favorites or the recent reports
                        startupreport = startupCandidates[parseInt(onstartup.substring(1))].path;
                        onstartup = "3"; //Execute report
                    }
                    var startupreportname = $("#onstartup-reportname").val();
                    var executionmode = $("#executionmode-select").val();
                    //connections
                    var connections = [];
                    profile.sources.forEach(function (source) {
                        connections.push(source.GUID + "\r" + $("#" + source.GUID).val());
                    });
                    _gateway.SetUserProfile($("#culture-select").val(), onstartup, startupreport, startupreportname, executionmode, connections, function () {
                        location.reload();
                    });
                }
            });
            SWIUtil.ShowHideControl($(".edit-profile"), profile.editprofile);
            SWIUtil.ShowHideControl($("#profile-close"), !profile.editprofile);
            initMcpTokens(profile);
            var $select = $("#onstartup-select");
            $select.selectpicker("destroy");
            $select.empty();
            $select.append(SWIUtil.GetOption("0", SWIUtil.tr("Default startup"), profile.onstartup));
            $select.append(SWIUtil.GetOption("1", SWIUtil.tr("Do not execute report"), profile.onstartup));
            $select.append(SWIUtil.GetOption("2", SWIUtil.tr("Execute the last report"), profile.onstartup));
            //Startup report of the profile (its name is optional)
            var fileName = function (path) { return path.substring(path.replace(/\\/g, "/").lastIndexOf("/") + 1).replace(/\.[^.]*$/, ""); };
            //GetOption sets the text as HTML: the names of the reports are encoded
            var encode = function (text) { return $("<div>").text(text).html(); };
            if (profile.startupreport)
                $select.append(SWIUtil.GetOption("3", SWIUtil.tr("Execute the report") + " '" + encode(profile.startupreportname || fileName(profile.startupreport)) + "'", profile.onstartup).attr("data-subtext", profile.startupreport));
            //Reports proposed in a searchable list: the favorites, then the last report executed and the recent reports (each report once)
            var startupCandidates = [];
            var addCandidates = function (label, items) {
                var $group = $("<optgroup>").attr("label", label);
                items.forEach(function (item) {
                    if (!item || !item.path || item.path == profile.startupreport || startupCandidates.some(function (c) { return c.path == item.path; }))
                        return;
                    startupCandidates.push({ path: item.path, name: item.name || fileName(item.path) });
                    $group.append(SWIUtil.GetOption("r" + (startupCandidates.length - 1), encode(item.name || fileName(item.path)), "").attr("data-subtext", item.path));
                });
                if ($group.children().length > 0)
                    $select.append($group);
            };
            addCandidates(SWIUtil.tr("Favorites"), SWIUtil._menu ? SWIUtil._menu.favorites : []);
            addCandidates(SWIUtil.tr("Recents"), [_main._lastReport].concat(SWIUtil._menu ? SWIUtil._menu.recentreports : []));
            $select.selectpicker({ liveSearch: true, showSubtext: true });
            $("#onstartup-reportname").val(profile.startupreportname);
            //The name follows the report chosen: a new report does not take the name of the previous startup report
            $select.unbind("change").on("change", function () {
                var val = $(this).val();
                if (val.startsWith("r"))
                    $("#onstartup-reportname").val(startupCandidates[parseInt(val.substring(1))].name);
                else if (val == "3")
                    $("#onstartup-reportname").val(profile.startupreportname);
            });
            $select = $("#executionmode-select");
            $select.selectpicker("destroy");
            $select.empty();
            $select.append(SWIUtil.GetOption("0", SWIUtil.tr("Default mode"), profile.executionmode));
            $select.append(SWIUtil.GetOption("1", SWIUtil.tr("Execute report in a new window"), profile.executionmode));
            $select.append(SWIUtil.GetOption("2", SWIUtil.tr("Execute report in the current window"), profile.executionmode));
            $select.append(SWIUtil.GetOption("3", SWIUtil.tr("Allow only execution in a new window"), profile.executionmode));
            $select.selectpicker();
            $select = $("#culture-select");
            var showCulturePicker = function () {
                // Rebuild the picker from scratch: select the value on the underlying
                // <select> first, then initialise bootstrap-select exactly once. A
                // selectpicker('refresh') after (re)init runs buildData() a second time,
                // which appends to the picker's internal model and doubles the rendered
                // text/options (1.14-beta3 behaviour) - see swi-ai.ts agent dropdown.
                $select.selectpicker("destroy");
                $select.val(profile.culture);
                $select.selectpicker();
                SWIUtil.ShowModal($("#profile-dialog"));
            };
            if ($select.children("option").length == 0) {
                _gateway.GetCultures(function (data) {
                    $select.append(SWIUtil.GetOption("", SWIUtil.tr("Default culture"), profile.culture));
                    for (var i = 0; i < data.length; i++) {
                        $select.append(SWIUtil.GetOption(data[i].id, data[i].val, profile.culture));
                    }
                    showCulturePicker();
                });
            }
            else {
                showCulturePicker();
            }
            const $connections = $("#default-connections");
            $("#default-connections").empty();
            if (profile.sources.length === 0 || !profile.editconnections) {
                $("#default-connections").parent().hide();
                $("#default-connections-title").parent().hide();
            }
            else {
                $("#default-connections").parent().show();
                $("#default-connections-title").parent().show();
                profile.sources.forEach(function (source) {
                    const $connectionDiv = $("<div class='row'>");
                    $connectionDiv.append($("<div class='col-sm-4' style='margin-top:8px'>").append($("<span>").html(source.name)));
                    const $connectionSelect = $("<select id='" + source.GUID + "' data-container='body' data-width='100%'></select>");
                    source.connections.forEach(function (connection) {
                        $connectionSelect.append(SWIUtil.GetOption(connection.GUID, connection.name, source.connectionGUID));
                    });
                    $connectionDiv.append($("<div class='col-sm-8' style='padding-bottom:5px;'>").append($connectionSelect));
                    $connections.append($connectionDiv);
                    $connectionSelect.selectpicker();
                });
            }
        });
    }
    SWIUtil.InitProfile = InitProfile;
})(SWIUtil || (SWIUtil = {}));
//# sourceMappingURL=swi-utils.js.map