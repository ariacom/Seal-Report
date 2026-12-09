"use strict";
/// <reference path="typings/jquery/JQuery.d.ts" />
/// <reference path="typings/main.d.ts" />
// AI panel
(function ($) {
    var $panel = $('#ai-chat-panel');
    var $toggle = $('#ai-panel-toggle');
    var $close = $('#ai-panel-close');
    var $newBtn = $('#ai-panel-new');
    var $input = $('#ai-panel-input');
    var $send = $('#ai-panel-send');
    var $messages = $('#ai-panel-messages');
    var $favBtn = $('#ai-panel-fav-btn');
    var $histBtn = $('#ai-panel-history-btn');
    var $histDrop = $('#ai-panel-history-dropdown');
    var $histWrap = $histBtn.parent(); // .ai-panel-dropdown-wrap
    var $samplesBtn = $('#ai-panel-samples-btn');
    var $samplesDrop = $('#ai-panel-samples-dropdown');
    var $samplesWrap = $samplesBtn.parent(); // .ai-panel-samples-wrap
    var $agentSelect = $('#ai-panel-agent-select');
    // Move dropdown to <body> so position:fixed is relative to the viewport,
    // not the transformed #ai-chat-panel (transform creates a new stacking context
    // that traps fixed-position descendants).
    $samplesDrop.appendTo('body');
    // ── File name helper ────────────────────────────────────────
    function sanitizeFileName(s) {
        return s.replace(/[\\/:*?"<>|]/g, ' ').replace(/\s+/g, ' ').trim().substring(0, 60) || 'chat';
    }
    // ── Response formatter ──────────────────────────────────────
    function attr(s) {
        return (s || '').replace(/"/g, '&quot;');
    }
    // Markdown table helpers: a table is a |...| header row followed by a |---|---|
    // separator row, then any number of |...| body rows.
    function isTableRow(line) {
        const t = line.trim();
        return t.length > 1 && t.charAt(0) === '|' && t.indexOf('|', 1) > 0;
    }
    function isTableSeparator(line) {
        return /^\|(\s*:?-+:?\s*\|)+\s*$/.test(line.trim());
    }
    function splitTableCells(line) {
        return line.trim().replace(/^\|/, '').replace(/\|$/, '').split('|')
            .map(function (c) { return c.trim(); });
    }
    function tableCellAlign(sep) {
        const left = sep.charAt(0) === ':', right = sep.charAt(sep.length - 1) === ':';
        if (left && right)
            return 'center';
        if (right)
            return 'right';
        return '';
    }
    // [[label]] or [[label|message]] suggestion links written by the AI (see AIAgent.ChatSuggestionsInstruction)
    const SuggestionRegex = /\[\[([^\[\]|\r\n]+)(?:\|([^\[\]\r\n]+))?\]\]/g;
    function formatResponse(text) {
        if (!text)
            return '';
        // Escape HTML to prevent XSS (including quotes, so escaped text is safe in attribute contexts too)
        text = text
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
        // Inline formatting applied within a single (already escaped) line.
        function inline(s) {
            // A marker inside a line (in a list item or a table cell): inline slot for the button
            s = s.replace(ReportActionMarker, '<span class="ai-report-action-slot" data-action="$1"></span>');
            // [[label]] or [[label|message]]: clickable suggestion putting the message in the prompt input
            s = s.replace(SuggestionRegex, function (_m, label, message) {
                return '<a href="#" class="ai-suggest" data-prompt="' + (message || label).trim() + '"><i class="fa fa-share"></i> ' + label.trim() + '</a>';
            });
            // `inline code`
            s = s.replace(/`([^`\r\n]+)`/g, '<code>$1</code>');
            // **bold**
            s = s.replace(/\*\*([^*\r\n]+)\*\*/g, '<strong>$1</strong>');
            return s;
        }
        // Render a parsed markdown table with a hover toolbar (copy for Excel, download CSV).
        function renderTable(header, aligns, body) {
            const cell = function (tag, value, col) {
                const a = aligns[col] ? ' style="text-align:' + aligns[col] + '"' : '';
                return '<' + tag + a + '>' + inline(value) + '</' + tag + '>';
            };
            let t = '<div class="ai-table-wrap">';
            t += '<div class="ai-table-actions">';
            t += '<button class="ai-bubble-action-btn ai-table-btn ai-table-copy" title="' + attr(SWIUtil.tr2('Copy for Excel')) + '"><i class="fa fa-copy"></i></button>';
            t += '<button class="ai-bubble-action-btn ai-table-btn ai-table-csv" title="' + attr(SWIUtil.tr2('Download CSV')) + '"><i class="fa fa-download"></i></button>';
            t += '</div>';
            t += '<div class="ai-table-scroll"><table class="ai-table"><thead><tr>';
            for (let c = 0; c < header.length; c++)
                t += cell('th', header[c], c);
            t += '</tr></thead><tbody>';
            for (const row of body) {
                t += '<tr>';
                for (let c = 0; c < header.length; c++)
                    t += cell('td', row[c] || '', c);
                t += '</tr>';
            }
            t += '</tbody></table></div></div>';
            return t;
        }
        const lines = text.split(/\r\n|\r|\n/);
        let html = '';
        let inList = false;
        const closeList = function () { if (inList) {
            html += '</ul>';
            inList = false;
        } };
        for (let i = 0; i < lines.length; i++) {
            const line = lines[i];
            // | header | row | followed by a |---|---| separator row
            if (isTableRow(line) && i + 1 < lines.length && isTableSeparator(lines[i + 1])) {
                closeList();
                const header = splitTableCells(line);
                const aligns = splitTableCells(lines[i + 1]).map(tableCellAlign);
                const body = [];
                i += 2;
                while (i < lines.length && isTableRow(lines[i])) {
                    body.push(splitTableCells(lines[i]));
                    i++;
                }
                i--;
                html += renderTable(header, aligns, body);
                continue;
            }
            // Report action marker on its own line: slot filled with the Execute button (fillReportActions)
            const ra = /^\s*\uE000(\d+)\uE001\s*$/.exec(line);
            if (ra) {
                closeList();
                html += '<div class="ai-panel-report-actions ai-report-action-slot" data-action="' + ra[1] + '"></div>';
                continue;
            }
            // # .. ###### headings
            const h = /^(#{1,6})\s+(.*)$/.exec(line);
            if (h) {
                closeList();
                html += '<div class="ai-h ai-h' + h[1].length + '">' + inline(h[2]) + '</div>';
                continue;
            }
            // - or * bullet lists
            const li = /^\s*[-*]\s+(.*)$/.exec(line);
            if (li) {
                if (!inList) {
                    html += '<ul class="ai-list">';
                    inList = true;
                }
                html += '<li>' + inline(li[1]) + '</li>';
                continue;
            }
            closeList();
            html += line.trim() === '' ? '<br>' : inline(line) + '<br>';
        }
        closeList();
        return html;
    }
    // ── Execute-report button factory ───────────────────────────
    function makeExecuteButton(path, name, outputGUID) {
        return $('<button>')
            .addClass('ai-panel-execute-btn')
            .html('<i class="fa fa-play"></i> ' + $('<span>').text(name).html())
            .on('click', function () { _gateway.ExecuteReport(path, '', outputGUID || ''); });
    }
    // ── Report actions placed in the answer ─────────────────────
    // The server (SWIGetAIAgentResponse) replaces each [EXECUTE_REPORT:...] tag by a marker
    // U+E000 <index in reportActions> U+E001 on its own line; formatResponse turns a marker
    // into an empty slot and fillReportActions puts the Execute button in it, so the button
    // stands where the AI wrote the tag (e.g. after "you can open the report:").
    const ReportActionMarker = /\uE000(\d+)\uE001/g;
    // Fills the slots of a bubble with the Execute buttons. Actions without a slot (a server
    // without markers) are returned in a row to append below the bubble, as before.
    function fillReportActions($bubble, actions) {
        const placed = [];
        $bubble.find('.ai-report-action-slot').each(function () {
            const $slot = $(this);
            const action = actions[parseInt($slot.attr('data-action') || '-1', 10)];
            if (!action) {
                $slot.remove();
                return;
            }
            makeExecuteButton(action.path, action.name, action.outputGUID).appendTo($slot);
            placed[actions.indexOf(action)] = true;
        });
        const rest = actions.filter(function (_a, i) { return !placed[i]; });
        if (rest.length === 0)
            return null;
        const $row = $('<div>').addClass('ai-panel-report-actions');
        rest.forEach(function (a) { makeExecuteButton(a.path, a.name, a.outputGUID).appendTo($row); });
        return $row;
    }
    // Saved chats keep the raw [EXECUTE_REPORT:path|name] tags: they get the same markers
    // as a live answer (path converted to the SWI format as the server does).
    function parseReportActions(text) {
        const actions = [];
        const re = /\[EXECUTE_REPORT:([^\]\|]+)\|([^\]\|]+)(?:\|([^\]]*))?\]/g;
        const cleaned = text.replace(re, function (_match, rawPath, name, outputGUID) {
            let swiPath;
            rawPath = rawPath.trim();
            if (/^Reports[\\\/]/.test(rawPath))
                swiPath = rawPath.substring('Reports'.length);
            else if (/^Personal[\\\/]/.test(rawPath))
                swiPath = ':' + rawPath.substring('Personal'.length);
            else
                swiPath = rawPath;
            actions.push({ path: swiPath, name: name.trim(), outputGUID: (outputGUID || '').trim() });
            return '\n\uE000' + (actions.length - 1) + '\uE001\n';
        });
        return { cleaned: cleaned.trim(), actions };
    }
    // Appends an AI answer (text with markers) and its Execute buttons to the messages.
    function appendAIAnswer(text, actions) {
        // Blank lines around a marker would add empty lines around the button: each marker on its own line.
        // Split instead of a regex on the whitespace around the markers (ambiguous \s* and \r?\n: exponential backtracking)
        const parts = (text || '').split(/(\uE000\d+\uE001)/);
        for (let i = 0; i < parts.length; i += 2) {
            if (i > 0)
                parts[i] = parts[i].trimStart();
            if (i < parts.length - 1)
                parts[i] = parts[i].trimEnd();
        }
        text = parts.filter(function (p, i) { return i % 2 === 1 || p !== ''; }).join('\n').trim();
        if (text) {
            const $bubble = makeAIBubble(formatResponse(text), text.replace(ReportActionMarker, ''));
            $messages.append($bubble);
            const $rest = fillReportActions($bubble, actions || []);
            if ($rest)
                $messages.append($rest);
        }
        else if (actions && actions.length > 0) {
            const $row = $('<div>').addClass('ai-panel-report-actions');
            actions.forEach(function (a) { makeExecuteButton(a.path, a.name, a.outputGUID).appendTo($row); });
            $messages.append($row);
        }
    }
    // ── Clipboard helper ────────────────────────────────────────
    function fallbackCopy(text) {
        var ta = document.createElement('textarea');
        ta.value = text;
        ta.style.position = 'fixed';
        ta.style.top = '-1000px';
        ta.style.opacity = '0';
        document.body.appendChild(ta);
        ta.focus();
        ta.select();
        try {
            document.execCommand('copy');
        }
        catch (e) { /* ignore */ }
        document.body.removeChild(ta);
    }
    function copyToClipboard(text) {
        if (navigator.clipboard && navigator.clipboard.writeText) {
            navigator.clipboard.writeText(text).catch(function () { fallbackCopy(text); });
        }
        else {
            fallbackCopy(text);
        }
    }
    // ── Markdown → plain text (for copying AI replies) ──────────
    function toPlainText(raw) {
        return (raw || '')
            .replace(SuggestionRegex, '$1') // keep only the suggestion label
            .replace(/^#{1,6}\s+/gm, '') // strip heading markers
            .replace(/\*\*([^*\r\n]+)\*\*/g, '$1') // strip bold markers
            .replace(/`([^`\r\n]+)`/g, '$1'); // strip inline-code markers
    }
    // ── Table export (copy for Excel / download CSV) ────────────
    // Reads back the rendered table so the export matches exactly what is displayed.
    // '—'/'–' placeholders the model uses for missing values become empty cells.
    function tableToRows($table) {
        const rows = [];
        $table.find('tr').each(function () {
            const row = [];
            $(this).children('th,td').each(function () {
                let v = $(this).text().trim();
                if (v === '—' || v === '–')
                    v = '';
                row.push(v);
            });
            rows.push(row);
        });
        return rows;
    }
    // Same rule as the server CSV renderer: Server Configuration CsvSeparator, else the list
    // separator of the Seal culture. Fallback (older Main view): locales using a decimal comma
    // expect ';' in Excel.
    function csvSeparator() {
        if (typeof csvListSeparator !== 'undefined' && csvListSeparator)
            return csvListSeparator;
        const locale = (typeof languageName !== 'undefined' && languageName) ? languageName : (navigator.language || 'en');
        try {
            return new Intl.NumberFormat(locale).format(1.1).indexOf(',') >= 0 ? ';' : ',';
        }
        catch (e) {
            return ',';
        }
    }
    function rowsToCsv(rows, sep) {
        return rows.map(function (r) {
            return r.map(function (v) {
                return (v.indexOf(sep) >= 0 || v.indexOf('"') >= 0 || /[\r\n]/.test(v)) ? '"' + v.replace(/"/g, '""') + '"' : v;
            }).join(sep);
        }).join('\r\n');
    }
    function rowsToTsv(rows) {
        return rows.map(function (r) {
            return r.map(function (v) { return v.replace(/[\t\r\n]+/g, ' '); }).join('\t');
        }).join('\n');
    }
    function downloadCsv(csv, fileName) {
        // UTF-8 BOM so Excel opens accented characters correctly
        const blob = new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8' });
        const a = document.createElement('a');
        a.href = URL.createObjectURL(blob);
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        setTimeout(function () { URL.revokeObjectURL(a.href); }, 1000);
    }
    // Delegated so it also works for bubbles restored from a saved chat.
    $messages.on('click', '.ai-table-btn', function (e) {
        e.stopPropagation();
        const $btn = $(this);
        const rows = tableToRows($btn.closest('.ai-table-wrap').find('table.ai-table'));
        if ($btn.hasClass('ai-table-copy')) {
            copyToClipboard(rowsToTsv(rows));
        }
        else {
            downloadCsv(rowsToCsv(rows, csvSeparator()), sanitizeFileName(SWIUtil.tr2('AI Agent')) + '.csv');
        }
    });
    // Suggestion link: put its message in the prompt input so it can be edited before sending (delegated, works for restored chats too)
    $messages.on('click', 'a.ai-suggest', function (e) {
        e.preventDefault();
        e.stopPropagation();
        const text = $(this).attr('data-prompt') || '';
        $input.val(text).trigger('input');
        const el = $input[0];
        if (el) {
            el.focus();
            el.setSelectionRange(text.length, text.length);
        }
    });
    // ── Bubble factories with hover action toolbars ─────────────
    function bubbleActionBtn(iconClass, title, handler) {
        return $('<button>')
            .addClass('ai-bubble-action-btn')
            .attr('title', title)
            .html('<i class="fa ' + iconClass + '"></i>')
            .on('click', function (e) {
            e.stopPropagation();
            handler();
        });
    }
    function makeUserBubble(text) {
        var $bubble = $('<div>').addClass('ai-panel-bubble user').text(text);
        var $actions = $('<div>').addClass('ai-bubble-actions');
        bubbleActionBtn('fa-copy', SWIUtil.tr2('Copy'), function () {
            copyToClipboard(text);
        }).appendTo($actions);
        bubbleActionBtn('fa-clipboard', SWIUtil.tr2('Copy and paste'), function () {
            copyToClipboard(text);
            $input.val(text).trigger('input');
            $input.focus();
        }).appendTo($actions);
        bubbleActionBtn('fa-paper-plane', SWIUtil.tr2('Copy, paste and send'), function () {
            copyToClipboard(text);
            $input.val(text).trigger('input');
            if (!$send.prop('disabled'))
                $send.trigger('click');
        }).appendTo($actions);
        // Rewind: drop this user turn and everything after it, then refill the input
        // so the message can be edited and re-sent.
        bubbleActionBtn('fa-undo', SWIUtil.tr2('Rewind to here'), function () {
            rewindToBubble($bubble, text);
        }).appendTo($actions);
        return $bubble.append($actions);
    }
    function makeAIBubble(html, rawText) {
        var $bubble = $('<div>').addClass('ai-panel-bubble ai').html(html);
        var $actions = $('<div>').addClass('ai-bubble-actions');
        bubbleActionBtn('fa-copy', SWIUtil.tr2('Copy'), function () {
            copyToClipboard(toPlainText(rawText));
        }).appendTo($actions);
        return $bubble.append($actions);
    }
    // ── Rewind conversation to a user bubble ────────────────────
    // Removes the selected user turn and everything after it (both in the UI and in the
    // server-side agent history), then puts the message text back into the input box so it
    // can be edited and re-sent. The bubble's position among the user bubbles maps 1:1 to
    // the agent's UserChatMessage list, so we send that 0-based index to the server.
    function rewindToBubble($bubble, text) {
        if (_requesting)
            return;
        var index = $bubble.prevAll('.ai-panel-bubble.user').length;
        _gateway.RewindAIAgent(index, function () {
            $bubble.nextAll().remove();
            $bubble.remove();
            $input.val(text).trigger('input');
            $input.focus();
            // Keep the saved chat in sync with the truncated conversation.
            if (_panelChatFileName) {
                _gateway.SaveAIAgentChat(_panelChatFileName, _panelChatInfos, function (saved) {
                    if (saved && saved.fileName)
                        _panelChatFileName = saved.fileName;
                }, undefined, false);
            }
        });
    }
    // ── Clear conversation (UI only) ────────────────────────────
    function clearConversation() {
        $messages.empty();
        $input.val('').trigger('input');
    }
    // ── Panel open / close ──────────────────────────────────────
    function openPanel() {
        $panel.addClass('ai-panel-open');
        $toggle.addClass('ai-panel-open').attr('title', SWIUtil.tr2('Hide AI Agent'));
        $('body').addClass('ai-panel-visible');
    }
    function closePanel() {
        $panel.removeClass('ai-panel-open');
        $toggle.removeClass('ai-panel-open').attr('title', SWIUtil.tr2('AI Agent'));
        $('body').removeClass('ai-panel-visible');
        closeDropdown();
    }
    $toggle.on('click', function () {
        $panel.hasClass('ai-panel-open') ? closePanel() : openPanel();
        savePanelState();
    });
    $close.on('click', function () {
        closePanel();
        savePanelState();
    });
    // ── Panel resize (drag handle) ──────────────────────────────
    var MIN_PANEL_WIDTH = 300;
    // Space always left to the report area on the right of the panel.
    var MIN_REPORT_WIDTH = 150;
    var $resizer = $('#ai-panel-resizer');
    function applyPanelWidth(px) {
        var maxWidth = Math.max(MIN_PANEL_WIDTH, window.innerWidth - MIN_REPORT_WIDTH);
        var clamped = Math.max(MIN_PANEL_WIDTH, Math.min(maxWidth, px));
        document.documentElement.style.setProperty('--ai-panel-width', clamped + 'px');
    }
    // Width set by the user (0 = default CSS width), persisted in the user profile.
    var _panelWidth = 0;
    // Remembers the panel state (open/closed + width) in the user profile across sessions.
    function savePanelState() {
        _gateway.SetAIPanelState($panel.hasClass('ai-panel-open'), _panelWidth, function () { });
    }
    $resizer.on('mousedown', function (e) {
        e.preventDefault();
        $('body').addClass('ai-resizing');
        function onMove(ev) {
            applyPanelWidth(ev.clientX);
        }
        function onUp() {
            document.removeEventListener('mousemove', onMove);
            document.removeEventListener('mouseup', onUp);
            $('body').removeClass('ai-resizing');
            var current = getComputedStyle(document.documentElement)
                .getPropertyValue('--ai-panel-width').trim();
            var width = parseInt(current, 10);
            if (width > 0 && width !== _panelWidth) {
                _panelWidth = width;
                savePanelState();
            }
        }
        document.addEventListener('mousemove', onMove);
        document.addEventListener('mouseup', onUp);
    });
    // Called by the main interface after each login: restores the panel state saved in the user profile.
    window.SWIAIPanel = {
        applyProfile: function (profile) {
            // A new login may be another user: reload the agent list on next open
            // and drop the conversation displayed for the previous session.
            _agentsLoaded = false;
            clearConversation();
            _panelChatFileName = '';
            setFavorite(false);
            if (!profile.hasagent) {
                closePanel();
                return;
            }
            _panelWidth = profile.aipanelwidth || 0;
            // One-time migration of the width previously stored in the browser.
            var migrated = false;
            try {
                var legacy = window.localStorage.getItem('ai-panel-width');
                if (legacy) {
                    window.localStorage.removeItem('ai-panel-width');
                    if (!_panelWidth && parseInt(legacy, 10) > 0) {
                        _panelWidth = parseInt(legacy, 10);
                        migrated = true;
                    }
                }
            }
            catch (e) { /* localStorage unavailable */ }
            if (_panelWidth > 0)
                applyPanelWidth(_panelWidth);
            else
                document.documentElement.style.removeProperty('--ai-panel-width');
            // Each login starts a new conversation (the server agent is reset by the login),
            // the previous ones stay available in Recents/Favorites.
            if (profile.aipanelopen) {
                openPanel();
                loadAgents();
            }
            else
                closePanel();
            if (migrated)
                savePanelState();
        }
    };
    // ── Agent selector ──────────────────────────────────────
    // Fetches the agents available to the current user. Shows the selectpicker
    // in the header always (≥ 1 agent). When only one is available the control
    // is disabled so it acts as a plain title label.
    var _agentsLoaded = false;
    // onReady is called once the current agent is selected on the server.
    function loadAgents(onReady) {
        if (_agentsLoaded)
            return;
        _agentsLoaded = true;
        _gateway.GetUserAgents(function (data) {
            var agents = data.agents || [];
            if (agents.length === 0)
                return;
            // Rebuild the options.
            $agentSelect.selectpicker('destroy');
            $agentSelect.empty();
            $.each(agents, function (_, a) {
                $('<option>').val(a.guid).text(a.name).appendTo($agentSelect);
            });
            // Disable when there is only one choice — serves as a read-only title.
            $agentSelect.prop('disabled', agents.length === 1);
            // Select the current agent on the underlying <select> BEFORE building the
            // picker. bootstrap-select 1.14 buildData() appends to its internal data
            // model, so a separate selectpicker('refresh') after init would list every
            // agent twice. Set the value first, then initialise the picker exactly once.
            // Always fall back to the first agent so the picker never sits on the empty
            // "Select agent" placeholder.
            var selectedGuid = data.selectedGuid;
            if (!selectedGuid || !agents.some(function (a) { return a.guid === selectedGuid; })) {
                selectedGuid = agents[0].guid;
                // Persist the default selection on the server so the next request uses it.
                _gateway.SelectAgent(selectedGuid, function () { if (onReady)
                    onReady(); });
            }
            else if (onReady)
                onReady();
            $agentSelect.val(selectedGuid);
            // Apply description tooltips to the dropdown items. bootstrap-select renders
            // the menu rows LAZILY on first open (the <ul> is empty until then), so the
            // items don't exist right after init nor on the 'loaded' event. Attach on the
            // 'shown' event — and re-attach on every open, because bootstrap-select may
            // rebuild the rows (which discards previously attached tooltips). Setting the
            // native title attribute first guarantees a tooltip even if Bootstrap's Tooltip
            // is unavailable; Bootstrap's Tooltip then upgrades it to a styled one and
            // consumes the attribute (getOrCreateInstance keeps re-attaching idempotent).
            $agentSelect.off('shown.bs.select').on('shown.bs.select', function () {
                var $items = $agentSelect.closest('.bootstrap-select').find('.dropdown-menu li a.dropdown-item');
                $.each(agents, function (i, a) {
                    if (!a.description)
                        return;
                    var el = $items.get(i);
                    if (!el)
                        return;
                    el.setAttribute('title', a.description);
                    window.bootstrap.Tooltip.getOrCreateInstance(el, { title: a.description, placement: 'right', container: 'body', trigger: 'hover' });
                });
            });
            $agentSelect.selectpicker({ width: 'auto' });
            // Force the picker button to display the selection. Setting the native
            // <select>.val() before init is not reliably reflected on the rendered
            // button, so push it through the plugin API too (safe: 'val' selects an
            // existing option, unlike 'refresh' which would re-append the data).
            $agentSelect.selectpicker('val', selectedGuid);
        });
    }
    $agentSelect.on('change', function () {
        var guid = $agentSelect.val();
        if (!guid)
            return;
        _gateway.SelectAgent(guid, function () {
            // Clear the conversation: the new agent has no prior context.
            _gateway.ClearAIAgent(function () {
                clearConversation();
                _panelChatFileName = '';
                setFavorite(false);
                // Refresh history lists so they reflect the newly selected agent.
                refreshHistoryLists();
            });
        });
    });
    // Load the agent list the first time the panel is opened.
    $toggle.on('click', function () {
        if ($panel.hasClass('ai-panel-open'))
            loadAgents();
    });
    // ── Chat persistence state ──────────────────────────────────
    var _panelChatFileName = '';
    var _panelChatInfos = [{ Key: 'Type', Value: 'ai-panel' }];
    // ── New conversation button ─────────────────────────────────
    $newBtn.on('click', function () {
        // One clear at a time: the server renders the system prompt (a few seconds), a new click meanwhile is ignored
        if ($newBtn.prop('disabled'))
            return;
        $newBtn.prop('disabled', true);
        _gateway.ClearAIAgent(function () {
            $newBtn.prop('disabled', false);
            clearConversation();
            _panelChatFileName = '';
            setFavorite(false);
        }, function () {
            $newBtn.prop('disabled', false);
        });
    });
    // ── Send button ─────────────────────────────────────────────
    var _requesting = false;
    var $currentTyping = null; // live "thinking" panel while a request runs
    var _thinkingSteps = []; // steps collected for the current request
    var _progressInterval = null;
    var $running = $('#ai-panel-running');
    var _runningInterval = null;
    var _runningDots = ['', '.', '..', '...'];
    var _runningDotIndex = 0;
    function setSendMode() {
        $send.find('.send-icon').html('&#10148;');
        $send.removeClass('ai-panel-cancel-btn');
        $input.prop('disabled', false);
        $send.prop('disabled', $input.val().trim() === '');
        $send.attr('title', '');
        if (_runningInterval !== null) {
            window.clearInterval(_runningInterval);
            _runningInterval = null;
        }
        $running.hide();
    }
    function setCancelMode() {
        $send.find('.send-icon').html('&#9632;');
        $send.addClass('ai-panel-cancel-btn');
        $input.prop('disabled', true);
        $send.prop('disabled', false);
        $send.attr('title', SWIUtil.tr2('Cancel'));
        _runningDotIndex = 0;
        $running.text(SWIUtil.tr2('Running')).show();
        _runningInterval = window.setInterval(function () {
            _runningDotIndex = (_runningDotIndex + 1) % _runningDots.length;
            $running.text(SWIUtil.tr2('Running') + _runningDots[_runningDotIndex]);
        }, 400);
    }
    // ── "Thinking" progress steps ───────────────────────────────
    // Live panel shown while a request runs: an animated header plus the list of
    // steps (skill loads, tool calls) streamed from the server via polling.
    function makeThinkingPanel() {
        var $panel = $('<div>').addClass('ai-panel-thinking');
        $('<div>').addClass('ai-thinking-header')
            .html('<span class="dot"></span><span class="dot"></span><span class="dot"></span>')
            .append($('<span>').addClass('ai-thinking-label').text(SWIUtil.tr2('Thinking') + '...'))
            .appendTo($panel);
        $('<div>').addClass('ai-thinking-steps').appendTo($panel);
        return $panel;
    }
    function addThinkingStep(text) {
        if (!$currentTyping || !text)
            return;
        // Suppress consecutive duplicates (the model can repeat the same step).
        if (_thinkingSteps.length > 0 && _thinkingSteps[_thinkingSteps.length - 1] === text)
            return;
        _thinkingSteps.push(text);
        $currentTyping.find('.ai-thinking-steps')
            .append($('<div>').addClass('ai-thinking-step').text(text));
        $messages[0].scrollTop = $messages[0].scrollHeight;
    }
    // Collapsed, persistent summary placed above the final answer ("Thought for N steps").
    function makeStepsSummary() {
        if (_thinkingSteps.length === 0)
            return null;
        var steps = _thinkingSteps.slice();
        var $wrap = $('<div>').addClass('ai-panel-steps');
        var $list = $('<div>').addClass('ai-steps-list').hide();
        steps.forEach(function (s) { $('<div>').addClass('ai-thinking-step').text(s).appendTo($list); });
        var label = SWIUtil.tr2('Thought for {0} steps').replace('{0}', String(steps.length));
        var $toggle = $('<div>').addClass('ai-steps-toggle')
            .html('<i class="fas fa-caret-right"></i> ').append($('<span>').text(label));
        $toggle.on('click', function () {
            var visible = $list.is(':visible');
            $list.toggle(!visible);
            $toggle.find('i').toggleClass('fa-caret-right', visible).toggleClass('fa-caret-down', !visible);
        });
        return $wrap.append($toggle).append($list);
    }
    function startProgressPolling() {
        stopProgressPolling();
        _progressInterval = window.setInterval(function () {
            _gateway.GetAIAgentProgress(function (data) {
                data.messages.forEach(addThinkingStep);
            });
        }, 600);
    }
    function stopProgressPolling() {
        if (_progressInterval !== null) {
            window.clearInterval(_progressInterval);
            _progressInterval = null;
        }
    }
    $input.on('input', function () {
        if (!_requesting)
            $send.prop('disabled', $input.val().trim() === '');
    });
    $input.on('keydown', function (e) {
        if (e.key === 'Enter' && !e.altKey) {
            e.preventDefault(); // suppress default newline
            if (!$send.prop('disabled'))
                $send.trigger('click');
        }
        // Alt+Enter → insert a newline at the cursor position
        if (e.key === 'Enter' && e.altKey) {
            e.preventDefault();
            const el = $input[0];
            const start = el.selectionStart;
            const end = el.selectionEnd;
            const val = el.value;
            el.value = val.substring(0, start) + '\n' + val.substring(end);
            el.selectionStart = el.selectionEnd = start + 1;
            $input.trigger('input'); // re-evaluate send-button state
        }
    });
    $send.on('click', function () {
        // ── Cancel mode: interrupt the in-flight request ──────────
        if (_requesting) {
            _gateway.CancelAIAgentResponse(null, null);
            stopProgressPolling();
            if ($currentTyping) {
                $currentTyping.remove();
                $currentTyping = null;
            }
            _requesting = false;
            setSendMode();
            const $cancelled = $('<div>').addClass('ai-panel-bubble ai cancelled').text(SWIUtil.tr2('Request cancelled.'));
            $messages.append($cancelled);
            $messages[0].scrollTop = $messages[0].scrollHeight;
            return;
        }
        const message = $input.val().trim();
        if (!message)
            return;
        // Append user bubble immediately
        const userBubble = makeUserBubble(message);
        $messages.append(userBubble);
        $messages[0].scrollTop = $messages[0].scrollHeight;
        $input.val('').trigger('input'); // clear + re-evaluate disabled state
        // Live "thinking" panel — animated header that fills with steps as they stream in
        _thinkingSteps = [];
        $currentTyping = makeThinkingPanel();
        $messages.append($currentTyping);
        $messages[0].scrollTop = $messages[0].scrollHeight;
        _requesting = true;
        setCancelMode();
        startProgressPolling();
        _gateway.GetAIAgentResponse(message, function (data) {
            stopProgressPolling();
            if ($currentTyping) {
                $currentTyping.remove();
                $currentTyping = null;
            }
            // Persist the steps as a collapsed "Thought for N steps" summary above the answer
            const $stepsSummary = makeStepsSummary();
            if ($stepsSummary)
                $messages.append($stepsSummary);
            // Answer with the Execute buttons where the AI proposes running one or more reports
            appendAIAnswer(data.response || '', (data.reportActions || []));
            // Muted usage line under the answer: tokens and/or cost text as set on the agent (cost formatted by the server)
            const usageParts = [];
            if (data.tokens)
                usageParts.push(Number(data.tokens).toLocaleString() + ' ' + SWIUtil.tr2('tokens'));
            if (data.cost)
                usageParts.push(SWIUtil.tr2('cost') + ' ' + data.cost);
            if (usageParts.length > 0)
                $messages.append($('<div>').addClass('ai-panel-usage').text(usageParts.join(' · ')));
            $messages[0].scrollTop = $messages[0].scrollHeight;
            _requesting = false;
            setSendMode();
            $input.focus();
            // Auto-save to Recents after every exchange.
            // On the first save, ask the AI to generate a friendly summary name
            // (the sanitized user message is sent as a fallback).
            var isFirstSave = !_panelChatFileName;
            var saveName = _panelChatFileName || sanitizeFileName(message);
            _gateway.SaveAIAgentChat(saveName, _panelChatInfos, function (saved) {
                if (saved && saved.fileName)
                    _panelChatFileName = saved.fileName;
            }, undefined, isFirstSave);
        }, function (_err) {
            stopProgressPolling();
            if ($currentTyping) {
                $currentTyping.remove();
                $currentTyping = null;
            }
            _requesting = false;
            setSendMode();
            $input.focus();
        });
    });
    // ── Favorite star toggle ────────────────────────────────────
    var _isFavorite = false;
    function setFavorite(state) {
        _isFavorite = state;
        $favBtn.find('i').toggleClass('fas', state).toggleClass('far', !state);
        $favBtn.toggleClass('fav-active', state);
        $favBtn.attr('title', state ? SWIUtil.tr2('Remove from favorites') : SWIUtil.tr2('Mark as favorite'));
    }
    $favBtn.on('click', function () {
        if (!_panelChatFileName)
            return;
        var newState = !_isFavorite;
        setFavorite(newState);
        _gateway.MarkAIAgentChatFavorite(_panelChatFileName, function (data) {
            if (data && typeof data.isFavorite !== 'undefined')
                setFavorite(data.isFavorite);
        });
    });
    // ── Favorites / MRU dropdown ────────────────────────────────
    function closeDropdown() { $histDrop.hide(); }
    function toggleDropdown() { $histDrop.toggle(); }
    $histBtn.on('click', function () {
        // No stopPropagation — letting the event reach Bootstrap's document handler
        // so navbar dropdowns can still close normally.
        toggleDropdown();
        // Fetch and populate lists whenever the dropdown is opening
        if ($histDrop.is(':visible')) {
            refreshHistoryLists();
        }
    });
    // Close our dropdown on any outside click.
    // We check the target rather than stopping propagation, so Bootstrap's own
    // document-level listener for navbar dropdowns is never blocked.
    $(document).on('click', function (e) {
        if (!$histWrap.is(e.target) && $histWrap.has(e.target).length === 0) {
            closeDropdown();
        }
    });
    // ── Sample prompts button ───────────────────────────────────
    function openSamplesDropdown() { $samplesDrop.show(); }
    function closeSamplesDropdown() { $samplesDrop.hide(); }
    function positionSamplesDropdown() {
        var rect = $samplesBtn[0].getBoundingClientRect();
        var dropW = 600;
        // Anchor the dropdown's bottom just above the button; it grows upward
        // (avoids a gap when the content is shorter than the max-height).
        var bottom = window.innerHeight - rect.top + 6;
        // Open to the right; clamp left so it stays inside the viewport
        var left = rect.right + 6;
        if (left + dropW > window.innerWidth - 8)
            left = window.innerWidth - dropW - 8;
        $samplesDrop.css({ bottom: bottom + 'px', left: left + 'px', right: 'auto', top: 'auto' });
    }
    $samplesBtn.on('click', function () {
        if ($samplesDrop.is(':visible')) {
            closeSamplesDropdown();
            return;
        }
        _gateway.GetAIAgentSamplePrompts(function (data) {
            var $list = $('#ai-panel-samples-list');
            $list.empty();
            var prompts = data.prompts || [];
            if (prompts.length === 0) {
                $list.append('<li class="ai-panel-dropdown-empty">' + SWIUtil.tr('No sample prompts defined') + '</li>');
            }
            else {
                $.each(prompts, function (_, prompt) {
                    $('<li>')
                        .attr('title', prompt)
                        .text(prompt)
                        .on('click', function () {
                        $input.val(prompt).trigger('input');
                        $input.focus();
                        closeSamplesDropdown();
                    })
                        .appendTo($list);
                });
            }
            positionSamplesDropdown();
            openSamplesDropdown();
        });
    });
    // Close samples dropdown on any outside click
    $(document).on('click', function (e) {
        if (!$samplesWrap.is(e.target) && $samplesWrap.has(e.target).length === 0) {
            closeSamplesDropdown();
        }
    });
    // ── Helper: refresh the history dropdown lists ──────────────
    function refreshHistoryLists() {
        _gateway.GetAIAgentChats(function (data) {
            var toMenuItems = function (list) {
                return (list || []).map(function (s) {
                    return { name: s.Name || s.FileName, path: s.FileName };
                });
            };
            window.aiPanel.setRecents(toMenuItems(data.recents));
            window.aiPanel.setFavorites(toMenuItems(data.favorites));
        });
    }
    // ── Helper: load a saved chat and replay it in the panel ────
    function loadChat(path, isFavorite) {
        _gateway.LoadAIAgentChat(path, isFavorite, function (session) {
            clearConversation();
            _panelChatFileName = path;
            setFavorite(isFavorite);
            if (session && session.Messages) {
                $.each(session.Messages, function (_, msg) {
                    if (msg.Type === 'UserChatMessage' && msg.Content) {
                        $messages.append(makeUserBubble(msg.Content));
                    }
                    else if (msg.Type === 'AssistantChatMessage' && msg.Content) {
                        const { cleaned, actions } = parseReportActions(msg.Content);
                        appendAIAnswer(cleaned, actions);
                    }
                });
                $messages[0].scrollTop = $messages[0].scrollHeight;
            }
        });
    }
    // ── Helper: build a list of <li> items ──────────────────────
    function buildList($ul, items, emptyMsg, isFavorite) {
        $ul.empty();
        if (!items || items.length === 0) {
            $ul.append('<li class="ai-panel-dropdown-empty">' + emptyMsg + '</li>');
            return;
        }
        $.each(items, function (_, item) {
            var $li = $('<li>').attr('title', item.name);
            // Label span (clicking it loads the chat)
            var $label = $('<span>').addClass('ai-chat-item-label').text(item.name);
            $label.on('click', function () {
                closeDropdown();
                if (!item.path)
                    return;
                loadChat(item.path, isFavorite);
            });
            // Rename button
            var $renameBtn = $('<button>').addClass('ai-chat-item-btn').attr('title', SWIUtil.tr2('Rename'))
                .html('<i class="fa fa-pencil"></i>');
            $renameBtn.on('click', function (e) {
                e.stopPropagation();
                // Replace label with an inline input
                var $input = $('<input>').addClass('ai-chat-item-rename-input')
                    .val(item.name).attr('maxlength', 60);
                $label.replaceWith($input);
                $input.focus().select();
                function commitRename() {
                    var newName = $input.val().trim();
                    if (!newName || newName === item.name) {
                        $input.replaceWith($label);
                        return;
                    }
                    _gateway.RenameAIAgentChat(item.path, newName, isFavorite, function (data) {
                        if (data && data.fileName) {
                            item.path = data.fileName;
                            item.name = data.name || newName;
                            $label.text(item.name);
                            $li.attr('title', item.name);
                        }
                        $input.replaceWith($label);
                        // If the renamed chat is the currently open one, update the tracked filename
                        if (_panelChatFileName === item.path || data && _panelChatFileName === data.fileName) {
                            _panelChatFileName = data.fileName;
                        }
                    });
                }
                $input.on('blur', commitRename);
                $input.on('keydown', function (ev) {
                    if (ev.key === 'Enter') {
                        ev.preventDefault();
                        commitRename();
                    }
                    if (ev.key === 'Escape') {
                        $input.replaceWith($label);
                    }
                });
            });
            // Delete button
            var $deleteBtn = $('<button>').addClass('ai-chat-item-btn ai-chat-item-btn-delete').attr('title', SWIUtil.tr2('Delete'))
                .html('<i class="fa fa-trash"></i>');
            $deleteBtn.on('click', function (e) {
                e.stopPropagation();
                _gateway.DeleteAIAgentChat(item.path, isFavorite, function () {
                    $li.remove();
                    // If deleting the currently open chat, reset the panel state
                    if (_panelChatFileName === item.path) {
                        _panelChatFileName = '';
                        setFavorite(false);
                    }
                    // Show empty message if the list is now empty
                    if ($ul.children().length === 0) {
                        $ul.append('<li class="ai-panel-dropdown-empty">' + emptyMsg + '</li>');
                    }
                });
            });
            // Favorite toggle button
            var $favItemBtn = $('<button>').addClass('ai-chat-item-btn ai-chat-item-btn-fav')
                .attr('title', isFavorite ? SWIUtil.tr2('Remove from favorites') : SWIUtil.tr2('Mark as favorite'))
                .html(isFavorite ? '<i class="fas fa-star"></i>' : '<i class="far fa-star"></i>');
            if (isFavorite)
                $favItemBtn.addClass('fav-active');
            $favItemBtn.on('click', function (e) {
                e.stopPropagation();
                _gateway.MarkAIAgentChatFavorite(item.path, function () {
                    refreshHistoryLists();
                });
            });
            // Action buttons container (hidden until hover via CSS)
            var $actions = $('<span>').addClass('ai-chat-item-actions')
                .append($favItemBtn).append($renameBtn).append($deleteBtn);
            $li.append($label).append($actions).appendTo($ul);
        });
    }
    // ── Public helpers ──────────────────────────────────────────
    window.aiPanel = {
        setFavorite: setFavorite,
        clearConversation: clearConversation,
        // Close panel, clear conversation, reset filename and favorite star.
        // Call this on logout so the panel is fully reset for the next user.
        reset: function () {
            // Abort the in-flight request state: stop the progress polling and running
            // animation, re-enable the input (the session is already cleared server-side,
            // so no server cancel call here).
            stopProgressPolling();
            if ($currentTyping) {
                $currentTyping.remove();
                $currentTyping = null;
            }
            _thinkingSteps = [];
            _requesting = false;
            setSendMode();
            closePanel();
            clearConversation();
            _panelChatFileName = '';
            setFavorite(false);
            // Force a refetch on next open: the next login may be a different user
            // with different agent rights.
            _agentsLoaded = false;
        },
        // Populate the two lists from menu data objects: [{name, path, ...}]
        setFavorites: function (items) {
            buildList($('#ai-panel-fav-list'), items, SWIUtil.tr('No favorites yet'), true);
        },
        setRecents: function (items) {
            buildList($('#ai-panel-mru-list'), items, SWIUtil.tr('No recent items'), false);
        }
    };
}(jQuery));
//# sourceMappingURL=swi-ai.js.map