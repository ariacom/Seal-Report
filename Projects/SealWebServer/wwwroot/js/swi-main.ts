/// <reference path="typings/jquery/JQuery.d.ts" />
/// <reference path="typings/datatables/types.d.ts" />
/// <reference path="typings/main.d.ts" />

var $waitDialog: JQuery;
var $editDialog: JQuery;
var $loginModal: JQuery;
var $securityModal: JQuery;
var $passwordResetModal: JQuery;
var $passwordResetModal2: JQuery;
var $outputPanel: JQuery;
var $propertiesPanel: JQuery;
var $elementDropDown: JQuery;

var _gateway: SWIGateway;
var _main: SWIMain;

declare var folderRightSchedule: number;
declare var folderRightEdit: number;
declare var dirSeparator: string;

declare var DataTable: any;

declare function redrawDataTables() : any;
declare function initScrollReport() : any;
declare function resetReportExecution() : any;
declare function setReportContent(selector: string, html: any) : any;

$(document).ready(function () {
    _gateway = new SWIGateway();
    _main = new SWIMain();
    _main.Process();
});

class SWIMain {
    public _profile: any = null;
    private _canEdit: boolean = false;
    public _folder: any = null;
    private _searchMode: boolean = false;
    private _clipboard: string[] = [];
    private _clipboardCut: boolean = false;
    private _folderpath: string = "\\";
    private _reportPath: string = "";
    public _lastReport: any = new Object();
    //Report executions requested in the current window: only the answer of the last one is shown
    private _reportRequest: number = 0;
    public _currentView: string = "folders";
    public _newWindow: boolean = true;
    public _reportIcon: string = "";
    public _tree!: SWIFolderTree;


    public Process() {
        $waitDialog = $("#wait-dialog");
        $editDialog = $("#edit-dialog");
        $loginModal = $("#login-modal");
        $securityModal = $("#security-modal");
        $passwordResetModal = $("#password-reset-modal");
        $passwordResetModal2 = $("#password-reset-modal2");
        $outputPanel = $("#output-panel");
        $propertiesPanel = $("#properties-panel");
        $elementDropDown = $("#element-dropdown");
        $("#menu-main-button").hide();

        SWIUtil.ShowModal($waitDialog);

        $("#search-pattern").keypress(function (e) {
            if ((e.keyCode || e.which) == 13) _main.search();
        });

        //Show/hide password button of the authentication dialogs
        $(document).off("click.authpassword").on("click.authpassword", ".auth-password-toggle", function () {
            const $input = $(this).siblings("input");
            const show = $input.attr("type") == "password";
            $input.attr("type", show ? "text" : "password");
            $(this).find("span").toggleClass("fa-eye", !show).toggleClass("fa-eye-slash", show);
        });

        //Mobile mode: collapse the expanded navbar menu after an action in it
        $("#navbar").on("click", "a.nav-link:not(.dropdown-toggle), .dropdown-item, #search-nav-item", function () {
            SWIUtil.CollapseNavbar();
        });

        SWIUtil.ShowHideControl($("#disconnect-nav-item,#login-nav-item,#main-container,#report-body,#menu-view-report,#nav_badge,.reportview,.folderview,#menu-main-button,#profile-nav-item,#webschedules-nav-item,#menu-agent-button,#search-pattern,#search-nav-item,#ai-panel-toggle,#ai-chat-panel"), false);
        //The authentication dialogs are real forms (Enter key and submit button both raise submit)
        $("#login-form").unbind("submit").on("submit", function (e) {
            e.preventDefault();
            _main.login();
        });

        $("#security-form").unbind("submit").on("submit", function (e) {
            e.preventDefault();
            _main.checkSecurityCode();
        });

        //Login without account (SealSecurity.AllowGuest): the Security Provider accepts an empty user name
        $("#login-guest").unbind("click").on("click", function (e) {
            e.preventDefault();
            $("#login-modal-info,#login-modal-error").text("");
            SWIUtil.HideModal($loginModal);
            SWIUtil.ShowModal($waitDialog);
            _gateway.Login("", "", function (data) { _main.loginSuccess(data) }, function (data) { _main.loginFailure(data, false) });
        });

        $("#login-password-reset").unbind("click").on("click", function (e) {
            e.preventDefault();
            SWIUtil.HideModal($loginModal);
            $("#password-reset-name").val("");
            SWIUtil.ShowModal($passwordResetModal);
        });

        $("#password-reset-form").unbind("submit").on("submit", function (e) {
            e.preventDefault();
            _gateway.ResetPassword(
                $("#password-reset-name").val() as string,
                function (data) {
                    SWIUtil.HideModal($passwordResetModal);
                    SWIUtil.ShowMessage("alert-success", SWIUtil.tr("If your identifier is valid, an email has been sent to reset your password."), 5000);
                    _main.showLogin();
                }
            );
        });

        $(".security-back-to-login").unbind("click").on("click", function (e) {
            e.preventDefault();
            window.location.reload();
        });

        SWIUtil.InitVersion();

        //Reset password
        const token = new URLSearchParams(window.location.search).get('ptoken');
        const guid = new URLSearchParams(window.location.search).get('guid');
        if (token && guid) {
            SWIUtil.HideModal($waitDialog);
            $("#password-reset-form2").unbind("submit").on("submit", function (e) {
                e.preventDefault();
                _gateway.ResetPassword2(
                    guid, token, $("#password-reset1").val() as string, $("#password-reset2").val() as string,
                    function (data) {
                        SWIUtil.HideModal($passwordResetModal2);
                        SWIUtil.ShowMessage("alert-success", SWIUtil.tr("Your password has been changed."), 5000);
                        _main.showLogin();
                    },
                    function (data) {
                        //Error displayed inside the modal: the global alert would be hidden behind the dialog (z-index 25000)
                        $("#password-reset-error2").removeClass("d-none").html(data.error);
                    }
                );
            });
            SWIUtil.ShowModal($passwordResetModal2);

            return;
        }

        //Parameter 'login' (e.g. the link 'Log in' of an accounts portal): show the login dialog instead of a session without account,
        //and also instead of a session already authenticated (closed first): otherwise, after a logout of the accounts portal, 'Log in'
        //went back at once with the account still open in Seal, without asking anything.
        //Removed from the address, so that a reload opens the usual session.
        //Parameter 'account' (with 'login'): address of the accounts portal to go back to once logged in (an account link of the profile, see SealSecurity.FindAccountLink),
        //kept in the session storage to survive the closing of a guest session or a reload of the translations.
        const askLogin = new URLSearchParams(window.location.search).has('login');
        const account = new URLSearchParams(window.location.search).get('account');
        if (account) sessionStorage.setItem('account', account);
        if (askLogin || account) {
            const url = new URL(window.location.href);
            url.searchParams.delete('login');
            url.searchParams.delete('account');
            window.history.replaceState(null, "", url.toString());
        }

        _gateway.GetUserProfile(
            function (data) {
                SWIUtil.ShowHideControl($("#login-password-reset"), data.showresetpassword);
                var login = sessionStorage.getItem('login');
                sessionStorage.removeItem('login');
                if (login) {
                    _main.loginFailure(data, true);
                }
                else if (askLogin && data.authenticated !== false) {
                    //Session of a guest or of an authenticated user: closed, then the login dialog
                    _gateway.Logout(function () { _main.showLogin(); });
                }
                else if (askLogin && data.authenticated != null && data.authenticated == false) {
                    _main.showLogin();
                }
                else if (data.authenticated != null && data.authenticated == false) {
                    //Try to login without authentication
                    _gateway.Login("", "", function (data) { _main.loginSuccess(data) }, function (data) { _main.loginFailure(data, true) });
                }
                else {
                    //User already connected
                    _main.loginSuccess(data);
                }
            }
        );

        //General handlers
        $(window).unbind("resize").on('resize', function () {
            _main.resize();
        });

        _main.initFolderSplitter();

    }

    //Drag handle between the folder tree and the report list (folders view).
    //Width is stored as a percentage of the row so it survives window resizing.
    private initFolderSplitter() {
        const DEFAULT_WIDTH = "33.333%";
        const MIN_TREE_PX = 180;   //keep the tree usable
        const MIN_LIST_PX = 320;   //keep the report list usable

        const applyWidth = (value: string) => {
            document.documentElement.style.setProperty("--folder-view-width", value);
        };

        //Restore the saved width.
        try {
            const saved = window.localStorage.getItem("swi-folder-view-width");
            if (saved) applyWidth(saved);
        } catch (e) { /* localStorage unavailable */ }

        const $splitter = $("#folder-splitter");

        $splitter.on("mousedown", function (e: JQuery.MouseDownEvent) {
            e.preventDefault();
            const row = document.querySelector(".swi-folder-row") as HTMLElement;
            if (!row) return;
            $("body").addClass("folder-resizing");

            const onMove = (ev: MouseEvent) => {
                const rect = row.getBoundingClientRect();
                if (rect.width <= 0) return;
                let px = ev.clientX - rect.left;
                px = Math.max(MIN_TREE_PX, Math.min(rect.width - MIN_LIST_PX, px));
                const pct = (px / rect.width) * 100;
                applyWidth(pct.toFixed(3) + "%");
            };
            const onUp = () => {
                document.removeEventListener("mousemove", onMove);
                document.removeEventListener("mouseup", onUp);
                $("body").removeClass("folder-resizing");
                const current = getComputedStyle(document.documentElement)
                    .getPropertyValue("--folder-view-width").trim();
                try { window.localStorage.setItem("swi-folder-view-width", current); }
                catch (err) { /* localStorage unavailable */ }
                _main.resize();
                redrawDataTables();
            };
            document.addEventListener("mousemove", onMove);
            document.addEventListener("mouseup", onUp);
        });

        //Double-click resets to the default split.
        $splitter.on("dblclick", function () {
            applyWidth(DEFAULT_WIDTH);
            try { window.localStorage.removeItem("swi-folder-view-width"); }
            catch (err) { /* localStorage unavailable */ }
            _main.resize();
            redrawDataTables();
        });
    }

    private loginSuccess(data: any) {
        if (data.securitycoderequired) {
            _main.showSecurityCode(data);
            return;
        }

        //Back to the accounts portal that asked for the login (parameter 'account'): the server opens the matching account link with its ticket, or the main page
        const account = sessionStorage.getItem('account');
        if (account && !data.guest) {
            sessionStorage.removeItem('account');
            window.location.href = _server + "AccountLink?account=" + encodeURIComponent(account) + "&sessionId=" + encodeURIComponent(data.sessionId || "");
            return;
        }

        //check if we have to reload translations
        if ((_main._profile && _main._profile.culture && _main._profile.culture != data.culture) || (languageName != data.language)) {
            $("body").css("opacity", "0.1");
            location.reload();
        }
        _main._profile = data;
        SWIUtil.ShowHideControl($("#ai-panel-toggle, #ai-chat-panel"), data.hasagent);
        //Restore the AI Agent panel state (open/closed, width) saved in the user profile
        if ((window as any).SWIAIPanel) (window as any).SWIAIPanel.applyProfile(data);
        _main._reportPath = "";
        _main._folder = null;
        _main._searchMode = false;
        _main._clipboard = [];
        _main._clipboardCut = false;
        _main._lastReport = new Object();
        _main.clearFilesTable();
        _main._newWindow = (_main._profile.executionmode === 1 || (_main._profile.executionmode === 0 && _main._profile.groupexecutionmode === 1));
        _main._reportIcon = (_main._newWindow ? "fa-solid fa-right-to-bracket" : "fa-solid fa-up-right-from-square");
        //disable current window, 0=Default, 1=NewWindow, 2=SameWindow, 3=AlwaysNewWindow
        if (_main._profile.executionmode === 3 || (_main._profile.executionmode === 0 && _main._profile.groupexecutionmode === 3)) {
            _main._newWindow = true;
            _main._reportIcon = "";
        }

        //Reset init state (ShowHideControl: a plain .show() cannot override the d-none set at init)
        SWIUtil.ShowHideControl($("#menu-main-button"), true);
        $("#nav_button,#brand-id").css("pointer-events", "");
        //Click on the product name: reload the page
        $("#brand-id").unbind("click").on("click", function (e) {
            e.preventDefault();
            window.location.href = WebApplicationName;
        });

        _main.showTreeView(true);

        $("#reload-nav-item,#execute_button,#restrictions_button,#reset_restrictions_button").addClass("reportview");

        $("#search-pattern").val("");

        $("body").children(".modal-backdrop").remove();
        SWIUtil.HideModal($loginModal);
        SWIUtil.HideMessages();
        $(".navbar-right").show();
        $("#footer-div").hide();

        SWIUtil.ShowHideControl($("#search-pattern,#search-nav-item"), true);
        SWIUtil.ShowHideControl($("#login-password-reset"), data.showresetpassword);
        $("#password").val("");
        $("#securitycode").val("");
        $("#login-modal-error").text("");
        $("#security-modal-error").text("");

        $("#main-container").css("display", "block");

        SWIUtil.RefreshMenu(_main);
        SWIUtil.InitSpinning();

        _main._currentView = "folders";
        if (_main._profile.showfolders) {
            _main.loadFolderTree();
            $("#nav_button").attr("title", SWIUtil.tr2("Toggle Report or Folders view"));
            $("#nav_button").removeClass("nopointer");
        }
        else {
            _main._currentView = "report";
            $("#nav_button").attr("title", "");
            $("#nav_button").addClass("nopointer");
        }

        //Refresh
        $("#refresh-nav-item").unbind("click").on("click", function () {
            _main.ReloadReportsTable();
        });

        //Reload and execute
        $("#reload-nav-item").unbind("click").on("click", function () {
            SWIUtil.ShowModal($waitDialog);
            _main.executeReportFromMenu(_main._lastReport.path, _main._lastReport.viewGUID, _main._lastReport.outputGUID, _main._lastReport.name);
        });

        //Folders
        $("#folders-nav-item").unbind("click").on("click", function () {
            $outputPanel.hide();
            $("#create-folder-name").val("");
            $("#rename-folder-name").val(_main._folder.path);

            SWIUtil.ShowHideControl($("#folder-rename").parent(), _main._folder.manage == 2);
            SWIUtil.ShowHideControl($("#folder-delete").parent(), _main._folder.isEmpty && _main._folder.manage == 2);

            $("#folder-create").unbind("click").on("click", function () {
                SWIUtil.HideModal($("#folder-dialog"));
                var newpath = _main._folder.path + (_main._folder.path == dirSeparator ? "" : dirSeparator) + $("#create-folder-name").val();
                _gateway.CreateFolder(newpath, function () {
                    _main._profile.folder = newpath;
                    _main.loadFolderTree();
                    SWIUtil.ShowMessage("alert-success", SWIUtil.tr("The folder has been created"), 5000);
                });
            });

            $("#folder-rename").unbind("click").on("click", function () {
                SWIUtil.HideModal($("#folder-dialog"));
                var newpath: string = $("#rename-folder-name").val() as string;
                _gateway.RenameFolder(_main._folder.path, newpath, function () {
                    _main._profile.folder = newpath;
                    _main.loadFolderTree();
                    SWIUtil.ShowMessage("alert-success", SWIUtil.tr("The folder has been renamed"), 5000);
                });
            });

            $("#folder-delete").unbind("click").on("click", function () {
                SWIUtil.HideModal($("#folder-dialog"));
                _gateway.DeleteFolder(_main._folder.path, function () {
                    _main._profile.folder = SWIUtil.GetDirectoryName(_main._folder.path);
                    _main.loadFolderTree();
                    SWIUtil.ShowMessage("alert-success", SWIUtil.tr("The folder has been deleted"), 5000);
                });
            });

            SWIUtil.ShowModal($("#folder-dialog"));
        });

        //Search
        $("#search-pattern").unbind("keypress").on("keypress", function (e) {
            if ((e.keyCode || e.which) == 13) {
                $outputPanel.hide();
                _main.search();
                return false;
            }
        });

        $("#search-nav-item").unbind("click").on("click", function () {
            $outputPanel.hide();
            _main.search();
        });

        //Profile
        SWIUtil.InitProfile(_main._profile);

        //My schedules
        SWISchedule.Init(_main._profile);

        //Disconnect, or Login for a guest (the guest session is closed, then the login dialog is shown)
        SWIUtil.ShowHideControl($("#disconnect-nav-item"), !_main._profile.guest);
        SWIUtil.ShowHideControl($("#login-nav-item"), _main._profile.guest);
        $("#disconnect-nav-item,#login-nav-item").unbind("click").on("click", function () {
            var guest = _main._profile.guest;
            SWIUtil.HideMessages();
            $outputPanel.hide();
            $("#report-body").empty();

            _gateway.Logout(function () {
                $("#report-body").empty();
                $("#nav_button").text("");
                SWIUtil.ShowHideControl($("#disconnect-nav-item,#login-nav-item,#main-container,#report-body,#menu-view-report,#nav_badge,.reportview,.folderview,#menu-main-button,#profile-nav-item,#webschedules-nav-item,#menu-agent-button,#search-pattern,#search-nav-item,#ai-panel-toggle,#ai-chat-panel"), false);
                if (window.aiPanel) window.aiPanel.reset();
                $("#login-modal-info").text(guest ? "" : $("#login-modal-info").data("text"));
                _main.showLogin();
            });
        });

        //Delete reports
        $("#report-delete-lightbutton").unbind("click").on("click", (event) => {
            if (!SWIUtil.IsEnabled($(event.currentTarget as HTMLElement))) return;
            $outputPanel.hide();

            var checked: number = $(".report-checkbox:checked").length;
            $("#message-title").html(SWIUtil.tr("Warning"));
            $("#message-text").html(SWIUtil.tr("Do you really want to delete the reports or files selected ?"));
            $("#message-cancel-button").html(SWIUtil.tr("Cancel"));
            $("#message-ok-button").html(SWIUtil.tr("OK"));
            $("#message-ok-button").unbind("click").on("click", function () {
                SWIUtil.HideModal($("#message-dialog"));
                SWIUtil.ShowModal($waitDialog);
                var paths: string = "";
                $(".report-checkbox:checked").each(function (key, value) {
                    paths += $(value).data("path") + "\n";
                });


                _gateway.DeleteFiles(paths, function () {
                    SWIUtil.ShowMessage("alert-success", checked + " " + SWIUtil.tr("report(s) or file(s) have been deleted"), 5000);
                    _main.ReloadReportsTable();
                    _main.refreshMenus();
                    SWIUtil.HideModal($waitDialog);
                });
            });
            SWIUtil.ShowModal($("#message-dialog"));
        });

        //Rename
        $("#report-rename-lightbutton").unbind("click").on("click", (event) => {
            if (!SWIUtil.IsEnabled($(event.currentTarget as HTMLElement))) return;
            $outputPanel.hide();

            var source: string = $(".report-checkbox:checked").first().data("path");
            if (source) {
                var filename: string | any = source.split(dirSeparator).pop();
                var extension: string | any = filename.split('.').pop();
                $("#report-name-save").unbind("click").on("click", function () {
                    SWIUtil.ShowModal($waitDialog);
                    var folder: string = _main._folder.path;
                    var destination: string = (folder != dirSeparator ? folder : "") + dirSeparator + $("#report-name").val() + "." + extension;
                    SWIUtil.HideModal($("#report-name-dialog"));

                    _gateway.MoveFile(source, destination, false, function () {
                        _main.ReloadReportsTable();
                        _main.refreshMenus();
                        SWIUtil.HideModal($waitDialog);
                        SWIUtil.ShowMessage("alert-success", SWIUtil.tr("The report or file has been renamed"), 5000);
                    });

                });
                $("#report-name").val(filename?.replace(/\.[^/.]+$/, ""));
                SWIUtil.ShowModal($("#report-name-dialog"));
            }
        });

        //Copy
        $("#report-copy-lightbutton").unbind("click").on("click", (event) => {
            if (!SWIUtil.IsEnabled($(event.currentTarget as HTMLElement))) return;
            $outputPanel.hide();
            _main.setClipboard(false, "report(s) or files(s) copied in the clipboard");
        });

        //Cut
        $("#report-cut-lightbutton").unbind("click").on("click", (event) => {
            if (!SWIUtil.IsEnabled($(event.currentTarget as HTMLElement))) return;
            $outputPanel.hide();
            _main.setClipboard(true, "report(s) or file(s) cut in the clipboard");
        });

        //Paste
        $("#report-paste-lightbutton").unbind("click").on("click", (event) => {
            if (!SWIUtil.IsEnabled($(event.currentTarget as HTMLElement))) return;
            $outputPanel.hide();
            _main.pasteClipboard("report(s) or file(s) processed", function (source, destination, cb) {
                _gateway.MoveFile(source, destination, !_main._clipboardCut, cb);
            });
        });

        //Paste as shortcut
        $("#report-shortcut-lightbutton").unbind("click").on("click", (event) => {
            if (!SWIUtil.IsEnabled($(event.currentTarget as HTMLElement))) return;
            $outputPanel.hide();
            _main.pasteClipboard("shortcut(s) created", function (source, destination, cb) {
                _gateway.CreateShortcut(source, destination, cb);
            });
        });


        //Upload
        $("#report-upload-lightbutton").unbind("click").on("click", function (e) {
            e.preventDefault();
            $("#upload-file").click();
        });

        $("#report-empty-bin-lightbutton").unbind("click").on("click", function (e) {
            e.preventDefault();
            $("#message-title").html(SWIUtil.tr("Warning"));
            $("#message-text").html(SWIUtil.tr("Do you really want to permanently delete all items in the recycle bin ?"));
            $("#message-cancel-button").html(SWIUtil.tr("Cancel"));
            $("#message-ok-button").html(SWIUtil.tr("OK"));
            $("#message-ok-button").unbind("click").on("click", function () {
                SWIUtil.HideModal($("#message-dialog"));
                _gateway.EmptyRecycleBin(function () {
                    _main.ReloadReportsTable();
                    _main.refreshMenus();
                    SWIUtil.ShowMessage("alert-success", SWIUtil.tr("The recycle bin has been emptied"), 5000);
                });
            });
            SWIUtil.ShowModal($("#message-dialog"));
        });

        $("#upload-file").on("change", function (e) {
            const fileInput = e.target as HTMLInputElement;
            if (fileInput.files && fileInput.files.length > 0) {
                const formData = new FormData();
                formData.append('file', fileInput.files[0]);
                formData.append('path', _main._folder.path);

                _gateway.UploadFile(formData, function (data) {
                    if (data.Status) {
                        _main.ReloadReportsTable();
                        _main.refreshMenus();
                        SWIUtil.ShowMessage("alert-success", data.Message, 5000);
                    }
                    else {
                        SWIUtil.ShowMessage("alert-danger", data.Message, 0);
                    }
                    // Clear the file input
                    fileInput.value = '';
                });
            }
        });

        _main.enableControls();
        _main.resize();

        //Start last report
        if (_main._profile.report) {
            _main.executeReportFromMenu(_main._profile.report, "", "", _main._profile.reportname);
        }
        else {
            _main.toggleFoldersReport(false);
            SWIUtil.HideModal($waitDialog);
        }

        SWIUtil.InitVersion();
    }

    private search() {
        SWIUtil.ShowModal($waitDialog);
        _gateway.Search(_main._folder.path, $("#search-pattern").val() as string, function (data) {
            _main._searchMode = true;
            _main.buildReportsTable(data);
            SWIUtil.HideModal($waitDialog);
        });
    }

    private loginFailure(data: any, firstTry: boolean) {
        SWIUtil.HideModal($waitDialog);
        if (!firstTry) $("#login-modal-error").text(SWIUtil.HtmlDecode(data.error));
        //No enableControls() here: the user is not connected, it would reveal the folders and reports of the previous session behind the dialog
        _main.showLogin();
    }

    private showLogin() {
        SWIUtil.HideModal($waitDialog);
        $("body").children(".modal-backdrop").remove();
        $("#footer-div").show();
        SWIUtil.ShowModal($loginModal);
    }

    private showSecurityCode(data: any) {
        if (data) $("#security-code-message").text(data.message);
        SWIUtil.HideModal($waitDialog);
        $("body").children(".modal-backdrop").remove();
        SWIUtil.ShowModal($securityModal);
    }

    private login() {
        $("#login-modal-info").text("");
        SWIUtil.HideModal($loginModal);
        SWIUtil.ShowModal($waitDialog);
        _gateway.Login($("#username").val() as string, $("#password").val() as string,
            function (data) {
                $("#password").val("");
                if (data.securitycoderequired) {
                    _main.showSecurityCode(data);
                }
                else {
                    _main.loginSuccess(data);
                }
            },
            function (data) {
                _main.loginFailure(data, false);
            });
    }

    private checkSecurityCode() {
        SWIUtil.HideModal($securityModal);
        SWIUtil.ShowModal($waitDialog);
        _gateway.CheckSecurityCode($("#securitycode").val() as string, $("#securitycode-trust").is(":checked"),
            function (data) {
                $("#securitycode").val("");
                $("#security-modal-error").text("");
                if (data.login) {
                    _main.showLogin();
                }
                else {
                    _main.loginSuccess(data);
                }
            },
            function (data) {
                SWIUtil.HideModal($waitDialog);
                $("#security-modal-error").text(SWIUtil.HtmlDecode(data.error));
                _main.showSecurityCode(null);
            });
    }

    private resize() {
        const wh = $(window).height() ?? 0;
        if (!SWIUtil.IsMobile()) {
            //Size each scrollable panel from its actual top to the bottom of the viewport,
            //so the panel itself scrolls and the window never overflows (no spurious scrollbar).
            const bottomMargin = 12;
            const $tree = $("#folder-tree");
            if ($tree.is(":visible")) $tree.height(wh - ($tree.offset()?.top ?? 0) - bottomMargin);
            const $table = $("#file-table-view");
            if ($table.is(":visible")) $table.height(wh - ($table.offset()?.top ?? 0) - bottomMargin);
        }
        else {
            $("#folder-tree").css("max-height", wh / 2 - 45);
        }
    }

    private enableControls() {
        let right = 0; //1 Execute,2 Shedule,3 Edit
        let files = false;
        let showFolders = false;
        if (_main._folder) {
            right = _main._folder.right;
            files = _main._folder.files;
        }
        if (_main._profile) {
            showFolders = _main._profile.showfolders;
        }

        $outputPanel.hide();
        SWIUtil.HideTooltip($('#back-to-top'));

        SWIUtil.EnableButton($("#report-edit-lightbutton"), right >= folderRightEdit && !files);
        const checked: number = $(".report-checkbox:checked").length;
        SWIUtil.EnableButton($("#report-rename-lightbutton"), checked == 1 && right >= folderRightEdit);
        SWIUtil.EnableButton($("#report-delete-lightbutton"), checked != 0 && right >= folderRightEdit);
        SWIUtil.EnableButton($("#report-cut-lightbutton"), checked != 0 && right >= folderRightEdit);
        SWIUtil.EnableButton($("#report-copy-lightbutton"), checked != 0 && right > 0);
        SWIUtil.EnableButton($("#report-paste-lightbutton"), (this._clipboard != null && this._clipboard.length > 0) && right >= folderRightEdit);
        SWIUtil.EnableButton($("#report-shortcut-lightbutton"), (this._clipboard != null && this._clipboard.length > 0) && right >= folderRightEdit);
        SWIUtil.ShowHideControl($("#report-upload-lightbutton"), _main._folder && _main._folder.upload && right >= folderRightEdit);
        SWIUtil.ShowHideControl($("#report-empty-bin-lightbutton"), _main._folder && _main._folder.type == "bin");

        SWIUtil.ShowHideControl($("#folders-nav-item"), _main._folder ? _main._folder.manage > 0 : false);
        //#file-menu is a desktop-only bar (Bootstrap "d-none d-sm-block"); those utilities are
        //display:...!important, so an inline display set by jQuery .toggle()/ShowHideControl cannot hide
        //it. Toggle the responsive "d-sm-block" class instead: present => visible on >=sm, removed => the
        //remaining "d-none" hides it everywhere (so a read-only user with no editable folder sees no bar).
        $("#file-menu").toggleClass("d-sm-block", _main._canEdit);

        SWIUtil.ShowHideControl($("#nav_button"), _main._reportPath != null && _main._reportPath != "");

        //Report or folders view
        const reportShown = _main._reportPath != "" && _main._currentView == "report";
        SWIUtil.ShowHideControl($("#menu-view-folders"), _main._currentView == "report" && showFolders);
        SWIUtil.ShowHideControl($("#menu-view-report"), _main._reportPath != "" && _main._currentView != "report");
        SWIUtil.ShowHideControl($(".reportview"), reportShown);
        SWIUtil.ShowHideControl($(".folderview"), _main._currentView != "report");
        //Dividers
        SWIUtil.ShowHideControl($(".menu-divider-folders-report"), (_main._reportPath != "" || _main._currentView == "report") && showFolders);
        //title color
        $("#nav_button").css("color", reportShown ? "#fff" : "#9d9d9d").css("outline", "none");

        $("#search-pattern").css("background", _main._searchMode ? "orange" : "white");

        //the visible view just changed (folders <-> report): re-size the scrollable panels
        _main.resize();
    }

    private loadFolderTree() {
        _gateway.GetRootFolders(function (data) {
            if (!_main._tree) _main._tree = new SWIFolderTree(document.getElementById("folder-tree") as HTMLElement);
            //build the tree; load() returns whether any folder grants the edit right
            _main._canEdit = _main._tree.load(data);

            _main._tree.onChanged(function () {
                _main.ReloadReportsTable();
            });

            setTimeout(function () {
                if (!_main._profile.folder || _main._profile.folder == "" || !_main._tree.getNode(_main._profile.folder)) _main._profile.folder = "";
                _main._folderpath = _main._profile.folder;
                _main._tree.deselectAll();
                if (_main._folderpath) _main._tree.selectNode(_main._folderpath);
            }, 500);
        });
    }

    //Rebuild the folder tree from the server, keeping the expanded nodes and the selected folder (or its nearest existing parent),
    //then reload the files of the selected folder.
    private refreshFolderTree() {
        if (!_main._tree) return;
        const expanded = _main._tree.getExpandedPaths();
        let selected = _main._tree.getSelected();
        _gateway.GetRootFolders(function (data) {
            _main._canEdit = _main._tree.load(data);
            _main._tree.expandPaths(expanded);
            while (selected && !_main._tree.getNode(selected)) selected = SWIUtil.GetDirectoryName(selected);
            if (selected) _main._tree.select(selected, false);
            _main._folderpath = _main._tree.getSelected() || "";
            if (_main._folderpath) _main.LoadReports(_main._folderpath);
            else _main.clearFilesTable();
            _main.enableControls();
        });
    }

    public ReloadReportsTable() {
        _main.LoadReports(_main._tree.getSelected());
    }

    /** Shows the panel of a report row (views and outputs, or schedules) with a wait message, returns its content */
    private openRowPanel($target: JQuery): JQuery {
        $outputPanel.hide();
        var $tableBody = $("#output-panel-content");
        $tableBody.empty();
        $tableBody.append($("<div class='output-item output-loading'>").append($("<span class='spinner-border spinner-border-sm me-1 align-middle' role='status' aria-hidden='true'>")).append($("<span>").html(" " + SWIUtil.tr("Please wait") + "...")));
        $outputPanel.css({
            'display': 'inline',
            'position': 'absolute',
            'z-index': '10000',
            'left': ($target.offset()?.left ?? 0) - ($outputPanel.width() ?? 0),
            'top': ($target.offset()?.top ?? 0) - 30,
            'opacity': 0.6
        }).show();

        $("#output-panel-close").unbind("click").on("click", function () {
            $outputPanel.hide();
        });
        $outputPanel.unbind("mouseleave").on("mouseleave", function () {
            $outputPanel.hide();
        });
        return $tableBody;
    }

    /** Positions the panel of a report row with its final size */
    private placeRowPanel($target: JQuery) {
        var top = ($target.offset()?.top ?? 0) + 40 - ($outputPanel.height() ?? 0);
        $outputPanel.css({ top: top, left: ($target.offset()?.left ?? 0) - ($outputPanel.width() ?? 0), position: 'absolute' });
    }

    public LoadReports(path: string | null) {
        if (!path) return;

        SWIUtil.StartSpinning();

        _gateway.GetFolderDetail(path, function (data) {
            _main._searchMode = false;
            _main._folder = data.folder;
            var selNode = _main._tree.getSelectedNode();
            _main._folder.isEmpty = (data.files.length == 0 && (!selNode || selNode.children.length == 0));
            _main.buildReportsTable(data);
            _main._profile.folder = path;
            SWIUtil.StopSpinning();
        });
    }

    //Snapshot the checked reports/files into the clipboard (copy or cut).
    private setClipboard(cut: boolean, message: string) {
        _main._clipboard = [];
        $(".report-checkbox:checked").each(function (key, value) {
            _main._clipboard[key] = $(value).data("path");
        });
        _main._clipboardCut = cut;
        _main.enableControls();
        SWIUtil.ShowMessage("alert-success", _main._clipboard.length.toString() + " " + SWIUtil.tr(message), 5000);
    }

    //Apply a per-item operation (move/copy or shortcut) to every clipboard entry.
    private pasteClipboard(message: string, op: (source: string, destination: string, cb: () => void) => void) {
        if (_main._clipboard.length == 0) return;
        SWIUtil.ShowModal($waitDialog);
        _main._clipboard.forEach(function (value, index) {
            var newName: string | undefined = value.split(dirSeparator).pop();
            var folder: string | undefined = _main._folder.path;
            var destination: string = (folder != dirSeparator ? folder : "") + dirSeparator + newName;
            op(value, destination, function () {
                if (index == _main._clipboard.length - 1) {
                    setTimeout(function () {
                        _main.ReloadReportsTable();
                        _main.refreshMenus();
                        SWIUtil.HideModal($waitDialog);
                        SWIUtil.ShowMessage("alert-success", _main._clipboard.length.toString() + " " + SWIUtil.tr(message), 5000);
                    }, 2000);
                }
            });
        });
    }

    private refreshMenus() {
        setTimeout(function () {
            SWIUtil.RefreshMenu(_main);
        }, 1000);
    }

    public executeReport(path: string, viewGUID: string, outputGUID: string) {
        _gateway.ExecuteReport(path, viewGUID, outputGUID);
        _main.refreshMenus();
    }

    private executeReportFromMenu(path: string, viewGUID: string, outputGUID: string, name: string) {
        $(".navbar-header,#navbar").addClass("disabled");

        //Report shown before: its polling and refresh are stopped, its pending answers ignored, its DataTables destroyed
        //(only its timers: the ones of the page, e.g. the AI Agent panel, keep running)
        const request = ++_main._reportRequest;
        resetReportExecution();
        $(".fixedHeader-floating").empty();
        $("#report-body").empty();
        $(window).unbind("scroll");

        $("#nav_button").text(name);
        _main._reportPath = path;
        _main._lastReport.path = path;
        _main._lastReport.viewGUID = viewGUID;
        _main._lastReport.outputGUID = outputGUID;
        _main._lastReport.name = name;
        //The tabs and buttons of the report are hidden until its view is rendered: Report.iBody.partial gives back
        //the 'reportview' class to the ones the report uses (no flash of Execute/Restrictions for a report without restrictions)
        const $reportControls = $("#report_button,#information_button,#message_button,#results_menu,#restrictions_button,#reset_restrictions_button,#execute_button,#reload-nav-item");
        SWIUtil.ShowHideControl($reportControls, false);
        //opacity 1: without the class, the folders/report transition of toggleFoldersReport() would leave them faded
        $reportControls.removeClass("reportview").css("opacity", "1");
        _main.toggleFoldersReport(true);

        _gateway.ExecuteReportFromMenu(_main._reportPath, viewGUID, outputGUID, function (data) {
            //another report was requested meanwhile (quick clicks): its answer is the one shown
            if (request !== _main._reportRequest) return;
            _main.toggleFoldersReport(true);
            $(".navbar-header,#navbar").removeClass("disabled");
            setReportContent("#report-body", data);
            initScrollReport();
            _main.enableControls();
            SWIUtil.HideModal($waitDialog);
            setTimeout(function () {
                _main.refreshMenus();
                _main._lastReport.name = $("#nav_button").text();
            }, 1000);
        }, function (data) {
            //Error: message, then the login page if the session was lost, otherwise back to the folders
            if (request !== _main._reportRequest) return;
            $(".navbar-header,#navbar").removeClass("disabled");
            SWIUtil.HideModal($waitDialog);
            SWIUtil.ShowMessage("alert-danger", data.error, 0);
            if (!data.authenticated) location.reload();
            else {
                _main._reportPath = "";
                _main.toggleFoldersReport(false);
            }
        });
    }
    private clearFilesTable() {
        var $tableHead = $("#file-table-head");
        var $tableBody = $("#file-table-body");
        if (!$("#file-table-head").is(':empty')) {
            const table = new DataTable('#file-table');
            table.destroy();
        }
        $tableHead.empty();
        $tableBody.empty();
    }

    private buildReportsTable(data: any) {
        var $tableHead = $("#file-table-head");
        var $tableBody = $("#file-table-body");
        _main.clearFilesTable();

        //Header
        var $tr = $("<tr>");
        $tableHead.append($tr);
        if (_main._canEdit) $tr.append($("<th style='width:22px;' class='nosort d-none d-sm-table-cell'><input id='selectall-checkbox' type='checkbox'/></th>"));
        $tr.append($("<th>").html(SWIUtil.tr("Report")));
        $tr.append($("<th style='width:200px;min-width:200px;text-align:right;white-space:nowrap' class='d-none d-sm-table-cell'>").html(SWIUtil.tr("Last modification")));

        //Body
        for (var i = 0; i < data.files.length; i++) {
            var file = data.files[i];
            if (file.right == 0) continue;

            $tr = $("<tr>");
            $tableBody.append($tr);
            //the checkbox (cut/copy/delete/rename) always acts on the file itself; for a shortcut the actions act on the resolved target
            if (_main._canEdit) $tr.append($("<td class='d-none d-sm-table-cell'>").append($("<input>").addClass("report-checkbox").prop("type", "checkbox").data("path", file.path)));
            var actionPath = (file.isshortcut && !file.broken && file.targetpath) ? file.targetpath : file.path;
            var $nameTd = $("<td>").data("path", actionPath).data("name", file.name).data("isReport", file.isreport);
            var $nameWrapper = $("<div>").addClass("report-name-cell");
            $nameWrapper.append($("<a>").addClass("report-name" + (file.broken ? " report-broken" : "")).data("path", actionPath).data("isReport", file.isreport).text(file.name));
            if (file.isshortcut) {
                var scTitle = file.broken ? SWIUtil.tr("Shortcut target not found") : (SWIUtil.tr("Shortcut to") + " " + file.targetpath);
                $nameWrapper.append($("<span>").addClass("report-shortcut-icon " + (file.broken ? "fa-solid fa-triangle-exclamation report-broken" : "fa-solid fa-share-nodes")).prop("title", scTitle));
            }
            if (file.istask) $nameWrapper.append($("<span>").addClass("report-kind-icon fa-solid fa-gears").prop("title", SWIUtil.tr2("Task: only the tasks are executed")));
            //Always visible (the buttons are shown on hover): opens the schedules of the report if the user can see them
            if (file.isscheduled) $nameWrapper.append($("<span>").addClass("report-schedule-icon fa-solid fa-clock" + (file.showschedules && !file.broken ? " report-schedule" : "")).prop("title", SWIUtil.tr2("This report has a schedule")));
            var $td = $("<div>").addClass("report-actions").data("path", actionPath).data("name", file.name).data("isReport", file.isreport);
            $nameWrapper.append($td);
            $nameTd.append($nameWrapper);
            $tr.append($nameTd);
            if (file.isreport && !file.broken) {
                if (_main._reportIcon !== null) {
                    var iconButton = $("<button>").prop("type", "button").prop("title", SWIUtil.tr2(_main._newWindow ? "Execute report in the current window" : "Execute report in a new window")).addClass("btn btn-secondary btn-table report-execute");
                    iconButton.append($("<span class='" + _main._reportIcon + "'></span>"));
                    $td.append(iconButton);
                }
                //Not shown if the report has only its main view and no output for the user
                if (file.showoutputs) {
                    var button = $("<button>").prop("type", "button").prop("title", SWIUtil.tr2("Views and outputs")).addClass("btn btn-secondary btn-table report-output");
                    button.append($("<span class='fa-solid fa-table-list'></span>"));
                    $td.append(button);
                }
                //Schedules of the report: full clock if the report has a schedule
                if (file.showschedules) {
                    button = $("<button>").prop("type", "button").prop("title", SWIUtil.tr2(file.isscheduled ? "This report has a schedule" : "Schedules")).addClass("btn btn-secondary btn-table report-schedule d-none d-sm-inline-block");
                    button.append($("<span class='" + (file.isscheduled ? "fa-solid" : "fa-regular") + " fa-clock'></span>"));
                    $td.append(button);
                }
                if (file.reportdownload) {
                    button = $("<button>").prop("type", "button").prop("title", SWIUtil.tr2("Download report")).addClass("btn btn-secondary btn-table report-download d-none d-sm-inline-block");
                    button.append($("<span class='fa-solid fa-circle-down'></span>"));
                    $td.append(button);
                }
                //No favorites for a guest: his profile lives only in the session
                if (!_main._profile.guest) {
                    button = $("<button>").prop("type", "button").prop("title", SWIUtil.tr2("Mark as favorite")).addClass("btn btn-secondary btn-table report-favorite d-none d-sm-inline-block");
                    if (file.isfavorite) button.append($("<span class='fa-solid fa-star'></span>"));
                    else button.append($("<span class='fa-regular fa-star'></span>"));
                    $td.append(button);
                }
            }
            $tr.append($("<td>").css({ "text-align": "right", "white-space": "nowrap" }).addClass("d-none d-sm-table-cell").text(file.last));
        }

        if (_main._canEdit) {
            var $cb = $("#selectall-checkbox");
            $cb.prop("checked", false);
            $cb.unbind("click").bind("click", function () {
                $(".report-checkbox").each(function (key, value) {
                    var isChecked = $cb.is(':checked');
                    $(value).prop("checked", isChecked);
                });
                _main.enableControls();
            });
        }

        $(".report-name").unbind("click").on("click", function (e) {
            $outputPanel.hide();
            var $target = $(e.currentTarget);
            if ($target.hasClass("report-broken")) {
                SWIUtil.ShowMessage("alert-danger", SWIUtil.tr("Shortcut target not found"), 5000);
                return;
            }
            const path = $target.data("path");
            const name = $target.data("name");
            if ($target.data("isReport")) {
                if (_main._newWindow) {
                    _main.executeReport(path, "", "");
                }
                else {
                    SWIUtil.ShowModal($waitDialog);
                    _main.executeReportFromMenu(path, "", "", name);
                }
            }
            else _gateway.ViewFile(path);
        });

        $(".report-execute").unbind("click").on("click", function (e) {
            $outputPanel.hide();
            const path = $(e.currentTarget).parent().data("path");
            const name = $(e.currentTarget).parent().data("name");
            if (!_main._newWindow) {
                _main.executeReport(path, "", "");
            }
            else {
                _main.executeReportFromMenu(path, "", "", name);
            }
        });

        //Clock button of the row or clock shown next to the report name
        $(".report-schedule").unbind("click").on("click", function (e) {
            e.stopPropagation();
            var $target = $(e.currentTarget);
            var path = $target.closest("td").data("path");
            var $tableBody = _main.openRowPanel($target);
            _gateway.GetReportDetail(path,
                function (data) {
                    $outputPanel.css("opacity", "1");
                    $tableBody.empty();
                    //A schedule saved or deleted changes the clock of the report
                    SWISchedule.FillPanel($tableBody, path, data, function () { _main.ReloadReportsTable(); });
                    _main.placeRowPanel($target);
                },
                function (data) {
                    SWIUtil.ShowMessage("alert-danger", data.error, 0);
                    $outputPanel.hide();
                }
            )
        });

        $(".report-download").unbind("click").on("click", function (e) {
            $outputPanel.hide();
            const path = $(e.currentTarget).parent().data("path");
            _gateway.ViewFile(path);
        });

        $(".report-favorite").unbind("click").on("click", function (e) {
            $outputPanel.hide();
            const path = $(e.currentTarget).parent().data("path");
            _gateway.MarkFavorite(path,
                function (data) {
                    SWIUtil.ShowMessage("alert-success", data.Message, 5000);
                    var icon = $(e.currentTarget).children("span");
                    icon.toggleClass("fa-solid");
                    icon.toggleClass("fa-regular");
                    SWIUtil.RefreshMenu(_main);
                });
        });

        $(".report-output").unbind("click").on("click", function (e) {
            var $target = $(e.currentTarget);
            var $tableBody = _main.openRowPanel($target);

            _gateway.GetReportDetail($target.parent().data("path"),
                function (data) {
                    $outputPanel.css("opacity", "1");
                    $tableBody.empty();
                    for (var i = 0; i < data.views.length; i++) {
                        var $item = $("<div>").addClass("output-item");
                        $item.append($("<a>").data("viewguid", data.views[i].guid).addClass("output-name").text(data.views[i].displayname));
                        $item.append($("<span>").addClass("output-type-badge").html(SWIUtil.tr("View")));
                        if (_main._reportIcon !== null) {
                            var button = $("<button>").data("viewguid", data.views[i].guid).data("name", data.views[i].displayname).prop("type", "button").addClass("btn btn-secondary btn-table output-execute");
                            button.append($("<span class='" + _main._reportIcon + "'></span>"));
                            $item.append(button);
                        }
                        $tableBody.append($item);
                    }
                    for (var i = 0; i < data.outputs.length; i++) {
                        var $item = $("<div>").addClass("output-item");
                        $item.append($("<a>").data("outputguid", data.outputs[i].guid).addClass("output-name").text(data.outputs[i].displayname));
                        $item.append($("<span>").addClass("output-type-badge output-type-output").html(SWIUtil.tr("Output")));
                        if (_main._reportIcon !== null) {
                            var button = $("<button>").data("outputguid", data.outputs[i].guid).data("name", data.outputs[i].displayname).prop("type", "button").addClass("btn btn-secondary btn-table output-execute");
                            button.append($("<span class='" + _main._reportIcon + "'></span>"));
                            $item.append(button);
                        }
                        $tableBody.append($item);
                    }
                    _main.placeRowPanel($target);


                    $(".output-execute").unbind("click").on("click", function (e) {
                        $outputPanel.hide();
                        if (!_main._newWindow) {
                            _main.executeReport($target.parent().data("path"), $(e.currentTarget).data("viewguid"), $(e.currentTarget).data("outputguid"));
                        }
                        else {
                            SWIUtil.ShowModal($waitDialog);
                            _main.executeReportFromMenu($target.parent().data("path"), $(e.currentTarget).data("viewguid"), $(e.currentTarget).data("outputguid"), $target.parent().data("name"));
                        }
                    });
                    $(".output-name").unbind("click").on("click", function (e) {
                        $outputPanel.hide();
                        if (!_main._newWindow) {
                            SWIUtil.ShowModal($waitDialog);
                            _main.executeReportFromMenu($target.parent().data("path"), $(e.currentTarget).data("viewguid"), $(e.currentTarget).data("outputguid"), $target.parent().data("name"));
                        }
                        else {
                            _main.executeReport($target.parent().data("path"), $(e.currentTarget).data("viewguid"), $(e.currentTarget).data("outputguid"));
                        }
                    });
                },
                function (data) {
                    SWIUtil.ShowMessage("alert-danger", data.error, 0);
                    $outputPanel.hide();
                }
            )
        });

        $("#file-table-view").scroll(function () {
            $outputPanel.hide();
        });

        var isMobile = SWIUtil.IsMobile();
        const filesTable = new DataTable($('#file-table'), {
            bSort: true,
            stateSave: true,
            aaSorting: [],
            bPaginate: !isMobile,
            sPaginationType: "full_numbers",
            iDisplayLength: 25,
            bInfo: !isMobile,
            bFilter: !isMobile,
            bAutoWidth: false,
            responsive: true,
            oLanguage: {
                oPaginate: {
                    sFirst: "|&lt;",
                    sPrevious: "&lt;&lt;",
                    sNext: ">>",
                    sLast: ">|"
                },
                sZeroRecords: SWIUtil.tr("No report"),
                sLengthMenu: SWIUtil.tr("Show _MENU_ reports"),
                sInfoPostFix: "",
            },
            columnDefs: [{
                targets: 'nosort',
                orderable: false
            }]
        });

        $(".report-checkbox").unbind("click").on("click", function () {
            _main.enableControls();
        });

        $('#file-table').unbind("page.dt").on('page.dt', function () {
            setTimeout(function () {
                $(".report-checkbox").unbind("click").on("click", function () {
                    _main.enableControls();
                });
            }, 200);
        });

        _main.enableControls();

        //DataTables Responsive measured the columns above while the table may still have been
        //hidden (#main-container / .folderview are only revealed later in the login flow): the
        //garbage widths then collapse the Name column (dtr-hidden) until a window resize.
        //Re-measure once the table actually gets laid out with a real width.
        const tableEl = document.getElementById("file-table");
        if (tableEl) {
            const ro = new ResizeObserver(function () {
                if (tableEl.offsetWidth > 0) {
                    ro.disconnect();
                    filesTable.responsive.recalc();
                }
            });
            ro.observe(tableEl);
        }
    }

    public showTreeView(show: boolean) {
        if (!show) {
            $("#folder-view").hide();
            $("#file-view").removeClass("col-sm-8").addClass("col-sm-12");
        }
        else {
            $("#folder-view").show();
            $("#file-view").removeClass("col-sm-12").addClass("col-sm-8");
        }
    }


    public toggleFoldersReport(viewreport: boolean, foldertoselect: string = "") {
        const fromReport = _main._currentView == "report";
        _main._currentView = (viewreport || !_main._profile.showfolders ? "report" : "folders");
        //Back to the folders: the folders may have been created or deleted meanwhile (by a report, a task, another user)
        if (fromReport && _main._currentView == "folders" && !foldertoselect) _main.refreshFolderTree();

        if (foldertoselect) { //Select a folder in the treeview
            _main._folderpath = foldertoselect;
            _main._tree.deselectAll();
            _main._tree.selectNode(_main._folderpath);
        }

        if (!viewreport) redrawDataTables();

        _main.enableControls();

        //transition
        const reportShown = _main._reportPath && _main._currentView == "report";
        $(!reportShown ? ".reportview" : ".folderview").css("opacity", "0.2");
        $(reportShown ? ".reportview" : ".folderview").css("opacity", "1");
    }
}

//A node of the folder tree
interface SWITreeNode {
    path: string;
    name: string;
    type: string;
    expand: boolean;
    children: string[];               //child folder paths (only .length is consumed by the caller)
    row: HTMLElement;                 //the clickable row element
    childUl: HTMLElement | null;      //the <ul> holding the children (null for a leaf)
    toggle: HTMLElement | null;       //the expand/collapse caret (null for a leaf)
}

//Lightweight folder treeview built on plain DOM + Bootstrap 5 styling.
//Replaces the former jQuery jstree plugin; exposes only the small API the web
//interface actually used (load / selection / node lookup / change notification).
class SWIFolderTree {
    private _container: HTMLElement;
    private _nodes: { [path: string]: SWITreeNode } = {};
    private _selected: string | null = null;
    private _onChanged: (() => void) | null = null;

    //Font Awesome icon per folder type (was the jstree "types" config)
    private _icons: { [type: string]: string } = {
        "default": "fa-regular fa-folder",
        "bin": "fa-regular fa-trash-can",
        "personal": "fa-solid fa-user",
        "reports": "fa-solid fa-chart-bar",
        "repository": "fa-regular fa-folder"
    };

    constructor(container: HTMLElement) {
        this._container = container;
    }

    public onChanged(cb: () => void) { this._onChanged = cb; }

    private fireChanged() { if (this._onChanged) this._onChanged(); }

    //(Re)build the tree from the nested folder data returned by GetRootFolders.
    //Returns true if any folder grants the edit right (folder.right == 4).
    public load(data: any[]): boolean {
        var self = this;
        this._container.innerHTML = "";
        this._nodes = {};
        this._selected = null;
        var canEdit = false;
        var rootUl = document.createElement("ul");

        var build = function (folders: any[], parentUl: HTMLElement) {
            for (var i = 0; i < folders.length; i++) {
                var f = folders[i];
                //A files-only folder (personal files folder, repository/Danger Zone folder) holds files, not
                //reports: the report management toolbar makes no sense there, so it must not grant the edit right.
                if (f.right == 4 && !f.files) canEdit = true;
                var hasChildren = f.folders && f.folders.length > 0;

                var li = document.createElement("li");
                var row = document.createElement("div");
                row.className = "swi-tree-node";
                row.setAttribute("role", "treeitem");

                var toggle = document.createElement("span");
                toggle.className = "swi-tree-toggle fa fa-caret-" + (f.expand ? "down" : "right") + (hasChildren ? "" : " empty");
                row.appendChild(toggle);

                var icon = document.createElement("span");
                icon.className = "swi-tree-icon " + (f.icon ? f.icon : (self._icons[f.type] || self._icons["default"]));
                row.appendChild(icon);

                var label = document.createElement("span");
                label.className = "swi-tree-label";
                label.textContent = (f.name == "" ? "Reports" : f.name);
                row.appendChild(label);

                li.appendChild(row);

                var node: SWITreeNode = {
                    path: f.path, name: f.name, type: f.type || "default", expand: !!f.expand,
                    children: [], row: row, childUl: null, toggle: hasChildren ? toggle : null
                };
                self._nodes[f.path] = node;

                (function (path) {
                    row.addEventListener("click", function () { self.select(path, true); });
                })(f.path);

                if (hasChildren) {
                    var childUl = document.createElement("ul");
                    childUl.className = "swi-tree-children" + (f.expand ? "" : " collapsed");
                    node.childUl = childUl;
                    (function (path) {
                        toggle.addEventListener("click", function (e) { e.stopPropagation(); self.toggleNode(path); });
                    })(f.path);
                    for (var j = 0; j < f.folders.length; j++) node.children.push(f.folders[j].path);
                    li.appendChild(childUl);
                    build(f.folders, childUl);
                }
                parentUl.appendChild(li);
            }
        };
        build(data, rootUl);
        this._container.appendChild(rootUl);

        //pre-select the root folder (empty name) silently, as jstree did via state.selected
        for (var p in this._nodes) {
            if (this._nodes[p].name == "") { this.select(p, false); break; }
        }
        return canEdit;
    }

    public toggleNode(path: string) {
        var n = this._nodes[path];
        if (!n || !n.childUl) return;
        n.expand = !n.expand;
        if (n.expand) n.childUl.classList.remove("collapsed");
        else n.childUl.classList.add("collapsed");
        if (n.toggle) {
            n.toggle.classList.remove("fa-caret-down", "fa-caret-right");
            n.toggle.classList.add(n.expand ? "fa-caret-down" : "fa-caret-right");
        }
    }

    //Expand every ancestor <ul> so the given node is visible.
    private expandAncestors(path: string) {
        var n = this._nodes[path];
        if (!n) return;
        var el: HTMLElement | null = n.row.parentElement ? n.row.parentElement.parentElement : null; //li -> ul
        while (el) {
            if (el.classList && el.classList.contains("swi-tree-children")) {
                el.classList.remove("collapsed");
                var parentLi = el.parentElement;
                var t = parentLi ? parentLi.querySelector(".swi-tree-node > .swi-tree-toggle") as HTMLElement | null : null;
                if (t) { t.classList.remove("fa-caret-right"); t.classList.add("fa-caret-down"); }
            }
            el = el.parentElement;
        }
    }

    //Select a node by path. Fires the change callback only when fire is true.
    public select(path: string, fire: boolean) {
        if (!this._nodes[path]) return;
        if (this._selected && this._nodes[this._selected]) this._nodes[this._selected].row.classList.remove("selected");
        this._selected = path;
        var node = this._nodes[path];
        node.row.classList.add("selected");
        this.expandAncestors(path);
        if (node.row.scrollIntoView) node.row.scrollIntoView({ block: "nearest" });
        if (fire) this.fireChanged();
    }

    //Public alias matching the previous jstree call sites (always notifies).
    public selectNode(path: string) { this.select(path, true); }

    public deselectAll() {
        var had = this._selected != null;
        if (this._selected && this._nodes[this._selected]) this._nodes[this._selected].row.classList.remove("selected");
        this._selected = null;
        if (had) this.fireChanged();
    }

    //Paths of the expanded nodes, to restore them after the tree is rebuilt
    public getExpandedPaths(): string[] {
        var result: string[] = [];
        for (var p in this._nodes) if (this._nodes[p].expand) result.push(p);
        return result;
    }

    public expandPaths(paths: string[]) {
        for (var i = 0; i < paths.length; i++) {
            var n = this._nodes[paths[i]];
            if (n && n.childUl && !n.expand) this.toggleNode(paths[i]);
        }
    }

    public getSelected(): string | null { return this._selected; }
    public getSelectedNode(): SWITreeNode | null { return this._selected ? this._nodes[this._selected] : null; }
    public getNode(path: string): SWITreeNode { return this._nodes[path]; }
}
