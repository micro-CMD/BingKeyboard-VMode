import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:ui' show Offset, Rect, Size;

import 'package:desktop_webview_window/desktop_webview_window.dart';
import 'package:flutter/material.dart';

import 'host_client.dart';

enum PanelPage { hidden, menu, calc, clipboard, phrases, transfer }

enum AppMode { hidden, panel, ai, settings }

enum AiScreen { providers, setup, chat, web }

class Candidate {
  final String t;
  final String s;
  final String k;
  const Candidate(this.t, this.s, this.k);
}

class AiMsg {
  final String role;
  final String content;
  const AiMsg(this.role, this.content);
}

class ChatEntry {
  final String kind; // system | user | assistant | error
  final String who;
  final String text;
  final String? avatar;
  const ChatEntry(this.kind, this.who, this.text, {this.avatar});
  factory ChatEntry.system(String t) => ChatEntry('system', '', t);
  factory ChatEntry.user(String t) => ChatEntry('user', '你', t);
  factory ChatEntry.assistant(String provider, String t) => ChatEntry(
        'assistant',
        provider == 'openrouter' ? 'OpenRouter' : 'AI',
        t,
        avatar: provider == 'openrouter' ? kAvatarOpenRouter : kAvatarGeneric,
      );
  factory ChatEntry.error(String t) => ChatEntry('error', '错误', t);
}

const String kAvatarOpenRouter =
    '89504e470d0a1a0a0000000d49484452000000140000001408060000008d891d0d000000017352474200aece1ce90000000467414d410000b18f0bfc6105000000097048597300000ec300000ec301c76fa8640000010549444154384f635053d3fa4f4dcc802e40291e351082434323ff1f3f7eeaffbb771ffffff9f30f2fdeb469eb7f2b2b3bdc064e9c38054313217cf6ec79ec06969757a228aaad6df89f9494fa7ffefc85ffbf7efd8e61103206a943315057d710eec59d3bf7600d067c86821c83622048034cd2d1d115c340105eb3663d864130ece717846a20c87b2089172f5e611884ae061d832c82a9811b080a03980290f7d10d03e1193366a318044a09204b90d5c00d343131872b04c534ba61a0a401723d2e97611808c2a0d84436146409481c14beb76fdfc5f02a3643510c0479f5ca956b189a0861ac61886c287a5811836161896120328e8e8e271ac38207af81e4e0c16f2000f8d76ced1bbb57040000000049454e44ae426082';
const String kAvatarGeneric =
    '89504e470d0a1a0a0000000d49484452000000140000001408060000008d891d0d000000017352474200aece1ce90000000467414d410000b18f0bfc6105000000097048597300000ec300000ec301c76fa8640000018249444154384fad94bf4b026118c7fd6b240d4b12c512a904fb25923508815343d4104412141404d220b4b93504ae6d0e4e4d2d81e4d2d274938338dde2e4f48def9be7ddfb3ee7a9d0c167b87bdee773eff33e774f281c8ee23f09990f4c9613db886f9627c45279b1662ee15aae82bdbb77949e2dc1c1fd0752c54b91e32b8cc492d83a7b11123ff2576f88ae66a60b192c3c7e8ac4208a4fdfda3168c2dcc5ab489887dd9bb61426f7cfc5c245d8283fe842ff5207e882d708ade6f8597b08d836aac65a963e11f20ca46c9c8c11fa36d0eff40285841e254cec9c8a20695800ac01aa9d912b0910f2d894305dba1641a7dc6edb42a969a3ef941d20cc9cd4fe84be0d5112fd52650708b931258c678f44502bd3537e907065bde076995d72833db4bc8d20aa414334a6080feb3f588ac45d21eb37dfb808fc5db5ef90f669c36016c5da979a019a90f00cb8753361169c4c8e434c1b3688e3c94cf2833bf3ca7c8584e5672b7521f0c23373ca9c29f4c2299d3ebe554de300e03d5f68ae73f80566aaa62b028dcc6c0000000049454e44ae426082';

String oneLine(String s, int maxLen) {
  var t = s.replaceAll('\r\n', ' ⏎ ').replaceAll('\n', ' ⏎ ').replaceAll('\r', ' ⏎ ').replaceAll('\t', ' ');
  while (t.contains('  ')) {
    t = t.replaceAll('  ', ' ');
  }
  t = t.trim();
  final runes = t.runes.toList();
  if (runes.length > maxLen) t = '${String.fromCharCodes(runes.take(maxLen))}…';
  return t;
}

String friendlyError(Object e) {
  var s = e.toString();
  if (s.startsWith('Exception: ')) s = s.substring(11);
  return s;
}

class AiConfig {
  String provider = 'openrouter';
  String openRouterKey = '';
  String openRouterModel = 'openai/gpt-4o-mini';
  String customUrl = '';
  String customKey = '';
  String customModel = 'gpt-4o-mini';

  AiConfig();

  factory AiConfig.from(Map<String, dynamic> m) {
    final c = AiConfig();
    c.provider = (m['provider']?.toString() ?? '').trim().isEmpty ? 'openrouter' : m['provider'].toString();
    c.openRouterKey = m['openRouterKey']?.toString() ?? '';
    c.openRouterModel = m['openRouterModel']?.toString() ?? 'openai/gpt-4o-mini';
    c.customUrl = m['customUrl']?.toString() ?? '';
    c.customKey = m['customKey']?.toString() ?? '';
    c.customModel = m['customModel']?.toString() ?? 'gpt-4o-mini';
    return c;
  }

  Map<String, dynamic> toMap() => {
        'provider': provider,
        'openRouterKey': openRouterKey,
        'openRouterModel': openRouterModel,
        'customUrl': customUrl,
        'customKey': customKey,
        'customModel': customModel,
      };

  bool hasProviderConfig(String p) =>
      p == 'custom' ? customUrl.trim().isNotEmpty : openRouterKey.trim().isNotEmpty;
}

class VModeController extends ChangeNotifier {
  VModeController({int? port}) : host = HostClient(port: port) {
    host.onEvent = _onEvent;
    host.onConnectionChanged = _onConnectionChanged;
  }

  final HostClient host;
  bool _disposed = false;

  // ------------------------------------------------------------------ mode
  AppMode mode = AppMode.hidden;
  AppMode? _resumeMode;

  // ------------------------------------------------------------------ panel
  PanelPage page = PanelPage.hidden;
  String expr = '';
  int sel = -1;
  int menuIndex = 0;
  int calcCmdMode = 0; // 0=calc, 1=PowerShell, 2=CMD
  bool cmdRunning = false;
  int scroll = 0;
  List<Candidate> calc = [];
  List<String> clips = [];
  List<String> phrases = [];
  String transferUrl = '';
  String transferText = '';
  int panelW = 590;
  int panelH = 400;
  int panelX = 0;
  int panelY = 0;
  Offset _anchor = Offset.zero;
  Rect _work = Rect.zero;
  int _gen = 0;
  bool _panelWindowShown = false;

  // ------------------------------------------------------------------ AI
  AiScreen aiScreen = AiScreen.providers;
  String aiProvider = 'openrouter';
  AiConfig aiConfig = AiConfig();
  final List<AiMsg> aiHistory = [];
  final List<ChatEntry> aiTranscript = [];
  bool aiBusy = false;
  String aiStatus = 'Enter 发送 · Shift+Enter 换行';
  String aiSetupError = '';

  final TextEditingController setupUrlCtrl = TextEditingController();
  final TextEditingController setupKeyCtrl = TextEditingController();
  final TextEditingController setupModelCtrl = TextEditingController();
  final TextEditingController askCtrl = TextEditingController();
  final FocusNode askFocus = FocusNode(debugLabel: 'ai-ask');

  // Doubao (WebView2)
  Webview? _webview;
  bool _webInitStarted = false;
  bool _webReparented = false;
  String aiWebError = '';
  bool aiWebLoading = true;
  bool _webNavLoadingSeen = false;
  StreamSubscription<WebviewLoadError>? _webErrorSub;
  Rect _lastWebBounds = const Rect.fromLTWH(0, 56, 560, 584);
  double _lastWebDpr = 1.0;

  // ------------------------------------------------------------------ settings
  bool setEnabled = true;
  bool setAutoStart = false;
  bool setShowRmb = true;
  bool setShowExpr = true;
  final TextEditingController ratesCtrl = TextEditingController();
  final TextEditingController phrasesCtrl = TextEditingController();
  String saveStatus = '';
  String dataDir = '';

  @override
  void dispose() {
    _disposed = true;
    host.dispose();
    try {
      _webErrorSub?.cancel();
    } catch (_) {}
    super.dispose();
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  // ------------------------------------------------------------------ connection

  void _onConnectionChanged(bool connected) {
    if (!connected && mode != AppMode.hidden) {
      mode = AppMode.hidden;
      _resumeMode = null;
      page = PanelPage.hidden;
      _panelWindowShown = false;
      aiBusy = false;
      _notify();
      WindowControl.hide();
    }
  }

  void _onEvent(String ev, Map<String, dynamic> d) {
    switch (ev) {
      case 'panel.open':
        _handlePanelOpen(d);
        break;
      case 'key':
        _handleKey(d);
        break;
      case 'panel.close':
        _handleHostPanelClose();
        break;
      case 'clipboard.changed':
        if (mode == AppMode.panel && page == PanelPage.clipboard) _loadClips();
        break;
      case 'settings.open':
        _openSettingsWindow();
        break;
    }
  }

  // ------------------------------------------------------------------ panel: host events

  void _handlePanelOpen(Map<String, dynamic> d) {
    if (mode == AppMode.ai || mode == AppMode.settings) {
      _resumeMode = mode;
    } else {
      _resumeMode = null;
    }
    double dnum(String k, double def) => (d[k] as num?)?.toDouble() ?? def;
    _anchor = Offset(dnum('ax', 0), dnum('ay', 0));
    _work = Rect.fromLTRB(dnum('wl', 0), dnum('wt', 0), dnum('wr', 1920), dnum('wb', 1040));
    if (_work.width < 200 || _work.height < 200) {
      _work = const Rect.fromLTRB(0, 0, 1920, 1040);
    }
    _gen++;
    mode = AppMode.panel;
    page = PanelPage.menu;
    expr = '';
    menuIndex = 0;
    sel = 0;
    calc = [];
    calcCmdMode = 0;
    cmdRunning = false;
    scroll = 0;
    _panelWindowShown = false;
    _layoutAndPosition();
  }

  Future<void> _handleHostPanelClose() async {
    if (mode != AppMode.panel) return;
    _gen++;
    _panelWindowShown = false;
    page = PanelPage.hidden;
    expr = '';
    await _exitPanelToResume();
  }

  Future<void> _exitPanelToResume() async {
    final resume = _resumeMode;
    _resumeMode = null;
    if (resume == AppMode.ai || resume == AppMode.settings) {
      mode = resume!;
      _notify();
      await WindowControl.showNormal(
        w: resume == AppMode.ai ? 560 : 548,
        h: resume == AppMode.ai ? 640 : 624,
        center: false,
        taskbar: resume == AppMode.settings,
        activate: false,
      );
      if (resume == AppMode.ai && aiScreen == AiScreen.web) {
        syncWebViewBounds(_lastWebBounds, _lastWebDpr);
      }
    } else {
      mode = AppMode.hidden;
      _notify();
      await WindowControl.hide();
    }
  }

  // ------------------------------------------------------------------ panel: input

  void _handleKey(Map<String, dynamic> d) {
    if (mode != AppMode.panel) return;
    final vk = (d['vk'] as num?)?.toInt() ?? 0;
    final ch = d['ch']?.toString() ?? '';
    final shift = d['shift'] == true;
    switch (vk) {
      case 0x1B:
        _escape();
        return;
      case 0x08:
        _backspace();
        return;
      case 0x0D:
        _enterCommit();
        return;
      case 0x26:
        _moveSelection(0, -1);
        return;
      case 0x28:
        _moveSelection(0, 1);
        return;
      case 0x25:
        _moveSelection(-1, 0);
        return;
      case 0x27:
        _moveSelection(1, 0);
        return;
      case 0x09:
        // Symbols page no longer exists in the panel (Win+. is used instead).
        return;
      case 0x2E:
        _deleteSelected();
        return;
      case 0x20:
        if (page == PanelPage.calc) {
          _handleChar(' ');
        } else {
          _enterCommit();
        }
        return;
    }
    if (vk == 0x09) return;
    if (ch.isNotEmpty) _handleChar(ch);
    // ignore: dead_code
    if (shift) {}
  }

  void _handleChar(String ch) {
    switch (page) {
      case PanelPage.menu:
        if (ch.length == 1 && ch.compareTo('1') >= 0 && ch.compareTo('8') <= 0) {
          menuIndex = ch.codeUnitAt(0) - 0x31;
          _activateMenu(menuIndex);
        } else if (_isCalcStartChar(ch)) {
          if (ch == '=') break;
          _openCalcWith(ch.toLowerCase());
        }
        break;
      case PanelPage.calc:
        if (ch == '\r' || ch == '\n' || ch == '\t') break;
        expr += ch;
        sel = 0;
        if (calcCmdMode == 0) {
          _evalCalc();
        } else if (!cmdRunning) {
          calc = [];
        }
        _layoutAndPosition();
        break;
      case PanelPage.clipboard:
        _digitCommit(ch, clips);
        break;
      case PanelPage.phrases:
        _digitCommit(ch, phrases);
        break;
      case PanelPage.transfer:
      case PanelPage.hidden:
        break;
    }
  }

  static bool _isCalcStartChar(String ch) {
    if (ch.length != 1) return false;
    final c = ch.codeUnitAt(0);
    if (c >= 0x30 && c <= 0x39) return true; // digits
    if (c >= 0x61 && c <= 0x7A) return true; // a-z
    if (c >= 0x41 && c <= 0x5A) return true; // A-Z
    return const ['+', '-', '*', '/', '(', ')', '^', '.', '%', '!', '='].contains(ch);
  }

  void _digitCommit(String ch, List<String> items) {
    if (ch.length != 1) return;
    final c = ch.codeUnitAt(0);
    if (c < 0x31 || c > 0x39) return;
    final idx = c - 0x31;
    if (idx < items.length) _commitAndClose(items[idx]);
  }

  void _openCalcWith(String initial) {
    _gen++;
    page = PanelPage.calc;
    expr = initial;
    sel = 0;
    calcCmdMode = 0;
    cmdRunning = false;
    scroll = 0;
    calc = [];
    _evalCalc();
    _layoutAndPosition();
  }

  void _setPage(PanelPage p) {
    _gen++;
    page = p;
    scroll = 0;
    calcCmdMode = 0;
    cmdRunning = false;
    switch (p) {
      case PanelPage.menu:
        sel = menuIndex;
        break;
      case PanelPage.calc:
        expr = '';
        calc = [];
        sel = 0;
        _evalCalc();
        break;
      case PanelPage.clipboard:
        clips = [];
        sel = -1;
        _loadClips();
        break;
      case PanelPage.phrases:
        phrases = [];
        sel = -1;
        _loadPhrases();
        break;
      case PanelPage.transfer:
        transferUrl = '';
        transferText = '';
        _loadTransfer();
        break;
      case PanelPage.hidden:
        break;
    }
    _layoutAndPosition();
  }

  Future<void> _loadClips() async {
    final g = _gen;
    try {
      final r = await host.request('getClips');
      if (g != _gen || page != PanelPage.clipboard || mode != AppMode.panel) return;
      final items = (r['items'] as List?) ?? const [];
      clips = items.map((e) => (e as Map)['text']?.toString() ?? '').toList();
      if (sel < 0 || sel >= clips.length) sel = clips.isNotEmpty ? 0 : -1;
      _layoutAndPosition();
    } catch (_) {}
  }

  Future<void> _loadPhrases() async {
    final g = _gen;
    try {
      final r = await host.request('getPhrases');
      if (g != _gen || page != PanelPage.phrases || mode != AppMode.panel) return;
      final items = (r['items'] as List?) ?? const [];
      phrases = items.map((e) => e.toString()).toList();
      if (sel < 0 || sel >= phrases.length) sel = phrases.isNotEmpty ? 0 : -1;
      _layoutAndPosition();
    } catch (_) {}
  }

  Future<void> _loadTransfer() async {
    final g = _gen;
    try {
      final r = await host.request('getTransfer');
      if (g != _gen || page != PanelPage.transfer || mode != AppMode.panel) return;
      transferUrl = r['url']?.toString() ?? '';
      transferText = r['text']?.toString() ?? '';
      _notify();
    } catch (_) {}
  }

  Future<void> _evalCalc() async {
    final g = ++_gen;
    final cur = expr;
    try {
      final r = await host.request('eval', {'expr': cur});
      if (g != _gen || mode != AppMode.panel || page != PanelPage.calc) return;
      final items = (r['items'] as List?) ?? const [];
      calc = items.map((e) {
        final m = e as Map;
        return Candidate(
          m['t']?.toString() ?? '',
          m['s']?.toString() ?? '',
          m['k']?.toString() ?? '',
        );
      }).toList();
      if (sel < 0 || sel >= calc.length) sel = calc.isNotEmpty ? 0 : -1;
      _layoutAndPosition();
    } catch (_) {}
  }

  void toggleCmdMode(int m) {
    _gen++;
    final leaving = calcCmdMode == m;
    calcCmdMode = leaving ? 0 : m;
    scroll = 0;
    cmdRunning = false;
    calc = [];
    if (calcCmdMode == 0) {
      sel = 0;
      _evalCalc();
    } else {
      sel = -1;
    }
    _layoutAndPosition();
  }

  Future<void> _runCalcCommand() async {
    if (cmdRunning) return;
    final cmd = expr.trim();
    if (cmd.isEmpty) return;
    final ps = calcCmdMode == 1;
    final g = ++_gen;
    cmdRunning = true;
    calc = [Candidate('${ps ? 'PS> ' : 'CMD> '}${oneLine(cmd, 120)}', '', 'cmdout')];
    sel = -1;
    scroll = 0;
    _layoutAndPosition();
    try {
      final r = await host.request('runCommand', {'mode': calcCmdMode, 'cmdline': cmd});
      if (g != _gen || mode != AppMode.panel || page != PanelPage.calc) return;
      cmdRunning = false;
      final err = r['error']?.toString() ?? '';
      final lines = (r['lines'] as List?) ?? const [];
      if (err.isNotEmpty) {
        calc.add(Candidate('[错误] $err', '', 'cmderr'));
      } else {
        for (final e in lines) {
          final m = e as Map;
          calc.add(Candidate(m['t']?.toString() ?? '', '', m['k']?.toString() ?? 'cmdout'));
        }
        calc.add(Candidate('[退出码 ${r['exit'] ?? -1}]', '', 'cmdsub'));
      }
      sel = calc.isNotEmpty ? 0 : -1;
      scroll = 0;
      _layoutAndPosition();
    } catch (e) {
      if (g != _gen || mode != AppMode.panel || page != PanelPage.calc) return;
      cmdRunning = false;
      calc.add(Candidate('[错误] ${friendlyError(e)}', '', 'cmderr'));
      sel = calc.isNotEmpty ? 0 : -1;
      scroll = 0;
      _layoutAndPosition();
    }
  }

  void _escape() {
    if (page == PanelPage.menu) {
      _closePanelToHost();
    } else {
      _setPage(PanelPage.menu);
    }
  }

  void _backspace() {
    if (page == PanelPage.calc) {
      if (expr.length > 1) {
        expr = expr.substring(0, expr.length - 1);
        sel = 0;
        if (calcCmdMode == 0) {
          _evalCalc();
        } else if (!cmdRunning) {
          calc = [];
        }
        _layoutAndPosition();
      } else {
        _setPage(PanelPage.menu);
      }
    } else {
      _setPage(PanelPage.menu);
    }
  }

  void _enterCommit() {
    switch (page) {
      case PanelPage.menu:
        _activateMenu(menuIndex);
        break;
      case PanelPage.calc:
        if (calcCmdMode != 0 && expr.trim().isNotEmpty) {
          _runCalcCommand();
        } else if (sel >= 0 && sel < calc.length) {
          _commitAndClose(calc[sel].t);
        }
        break;
      case PanelPage.clipboard:
        if (sel >= 0 && sel < clips.length) _commitAndClose(clips[sel]);
        break;
      case PanelPage.phrases:
        if (sel >= 0 && sel < phrases.length) _commitAndClose(phrases[sel]);
        break;
      case PanelPage.transfer:
        _copyTransferUrl();
        break;
      case PanelPage.hidden:
        break;
    }
  }

  void _activateMenu(int i) {
    switch (i) {
      case 0:
        _setPage(PanelPage.calc);
        break;
      case 1:
        _setPage(PanelPage.clipboard);
        break;
      case 2:
        _setPage(PanelPage.phrases);
        break;
      case 3:
        _closePanelForAction(() async {
          host.send('action', {'name': 'voice'});
        });
        break;
      case 4:
        _closePanelForAction(() async {
          host.send('action', {'name': 'symbols'});
        });
        break;
      case 5:
        _closePanelForAction(_openAiWindow);
        break;
      case 6:
        _setPage(PanelPage.transfer);
        break;
      case 7:
        _closePanelForAction(_openSettingsWindow);
        break;
    }
  }

  void copyTransferUrl() {
    _copyTransferUrl();
  }

  Future<void> _copyTransferUrl() async {
    final url = transferUrl;
    try {
      await host.request('copyText', {'text': url});
    } catch (_) {}
    _closePanelToHost();
  }

  void _moveSelection(int dx, int dy) {
    switch (page) {
      case PanelPage.menu:
        {
          var row = menuIndex ~/ 2;
          var col = menuIndex % 2;
          if (dx != 0) col = (col + dx + 2) % 2;
          if (dy != 0) row = (row + dy + 4) % 4;
          var next = row * 2 + col;
          if (next >= 8) next = 7;
          menuIndex = next;
          sel = menuIndex;
          _notify();
        }
        break;
      case PanelPage.calc:
        if (calc.isNotEmpty) {
          if (sel < 0) sel = 0;
          sel = (sel + dy).clamp(0, calc.length - 1);
          _ensureCalcScroll();
          _notify();
        }
        break;
      case PanelPage.clipboard:
        if (clips.isNotEmpty) {
          if (sel < 0) sel = 0;
          sel = (sel + dy + clips.length) % clips.length;
          _ensureListScroll(clips.length);
          _notify();
        }
        break;
      case PanelPage.phrases:
        if (phrases.isNotEmpty) {
          if (sel < 0) sel = 0;
          sel = (sel + dy + phrases.length) % phrases.length;
          _ensureListScroll(phrases.length);
          _notify();
        }
        break;
      default:
        break;
    }
  }

  void _deleteSelected() {
    if (page == PanelPage.clipboard && sel >= 0 && sel < clips.length) {
      _removeClip(sel);
    }
  }

  Future<void> _removeClip(int index) async {
    final g = _gen;
    try {
      final r = await host.request('removeClip', {'index': index});
      if (g != _gen || page != PanelPage.clipboard || mode != AppMode.panel) return;
      final items = (r['items'] as List?) ?? const [];
      clips = items.map((e) => (e as Map)['text']?.toString() ?? '').toList();
      if (sel >= clips.length) sel = clips.length - 1;
      _layoutAndPosition();
    } catch (_) {}
  }

  void onPanelWheel(double scrollDeltaY) {
    if (mode != AppMode.panel) return;
    var n = 0;
    var visible = 0;
    if (page == PanelPage.calc) {
      n = calc.length;
      visible = calcVisibleCount();
    } else if (page == PanelPage.clipboard) {
      n = clips.length;
      visible = listVisibleCount(n);
    } else if (page == PanelPage.phrases) {
      n = phrases.length;
      visible = listVisibleCount(n);
    } else {
      return;
    }
    if (n == 0) return;
    // Wheel up (negative dy) scrolls toward the top, like the legacy panel.
    final delta = scrollDeltaY < 0 ? -3 : 3;
    final maxScroll = (n - visible).clamp(0, n);
    final ns = (scroll + delta).clamp(0, maxScroll);
    if (ns != scroll) {
      scroll = ns;
      _layoutAndPosition();
    }
  }

  void tapCalcRow(int index) {
    if (index >= 0 && index < calc.length) {
      sel = index;
      _commitAndClose(calc[index].t);
    }
  }

  void tapClipRow(int index) {
    if (index >= 0 && index < clips.length) {
      sel = index;
      _commitAndClose(clips[index]);
    }
  }

  void tapPhraseRow(int index) {
    if (index >= 0 && index < phrases.length) {
      sel = index;
      _commitAndClose(phrases[index]);
    }
  }

  void tapMenu(int index) {
    menuIndex = index;
    _activateMenu(index);
  }

  // ------------------------------------------------------------------ panel: layout

  double get _workHeight => _work.height < 200 ? 1040.0 : _work.height;

  int calcVisibleCount() {
    if (calc.isEmpty) return 0;
    final rowH = calcCmdMode != 0 ? 22.0 : 42.0;
    final maxH = _workHeight - 120;
    var maxRows = ((maxH - 144 - 6 - 22 - 16) / rowH).floor();
    if (maxRows < 4) maxRows = 4;
    return calc.length < maxRows ? calc.length : maxRows;
  }

  int listVisibleCount(int n) {
    if (n <= 0) return 0;
    final maxH = _workHeight - 120;
    var maxRows = ((maxH - 58 - 6 - 22 - 16) / 42.0).floor();
    if (maxRows < 3) maxRows = 3;
    return n < maxRows ? n : maxRows;
  }

  void _ensureCalcScroll() {
    if (page != PanelPage.calc) return;
    final visible = calcVisibleCount();
    if (visible <= 0) {
      scroll = 0;
      return;
    }
    if (sel < 0) sel = 0;
    if (sel < scroll) scroll = sel;
    if (sel >= scroll + visible) scroll = sel - visible + 1;
    final maxScroll = calc.length - visible;
    if (scroll > maxScroll) scroll = maxScroll < 0 ? 0 : maxScroll;
    if (scroll < 0) scroll = 0;
  }

  void _ensureListScroll(int n) {
    final visible = listVisibleCount(n);
    if (visible <= 0) {
      scroll = 0;
      return;
    }
    if (sel < scroll) scroll = sel;
    if (sel >= scroll + visible) scroll = sel - visible + 1;
    final maxScroll = n - visible;
    if (scroll > maxScroll) scroll = maxScroll < 0 ? 0 : maxScroll;
    if (scroll < 0) scroll = 0;
  }

  Size _computeSize() {
    switch (page) {
      case PanelPage.menu:
        return const Size(360, 240);
      case PanelPage.calc:
        {
          const w = 590.0;
          const listTop = 144.0;
          if (calc.isEmpty) {
            return Size(w, listTop + 26 + 6 * 27 + 10 + 22 + 16);
          }
          final rowH = calcCmdMode != 0 ? 22.0 : 42.0;
          final visible = calcVisibleCount();
          final maxScroll = calc.length - visible;
          if (scroll > maxScroll) scroll = maxScroll < 0 ? 0 : maxScroll;
          if (scroll < 0) scroll = 0;
          return Size(w, listTop + visible * rowH + 6 + 22 + 16);
        }
      case PanelPage.clipboard:
        {
          if (clips.isEmpty) return const Size(590, 184);
          final visible = listVisibleCount(clips.length);
          final maxScroll = clips.length - visible;
          if (scroll > maxScroll) scroll = maxScroll < 0 ? 0 : maxScroll;
          if (scroll < 0) scroll = 0;
          return Size(590, 58 + visible * 42.0 + 6 + 22 + 16);
        }
      case PanelPage.phrases:
        {
          if (phrases.isEmpty) return const Size(590, 184);
          final visible = listVisibleCount(phrases.length);
          final maxScroll = phrases.length - visible;
          if (scroll > maxScroll) scroll = maxScroll < 0 ? 0 : maxScroll;
          if (scroll < 0) scroll = 0;
          return Size(590, 58 + visible * 42.0 + 6 + 22 + 16);
        }
      case PanelPage.transfer:
        return const Size(590, 322);
      case PanelPage.hidden:
        return const Size(590, 400);
    }
  }

  Future<void> _layoutAndPosition() async {
    if (mode != AppMode.panel || page == PanelPage.hidden) return;
    final size = _computeSize();
    var w = size.width.round();
    var h = size.height.round();
    final work = _work.width < 200
        ? const Rect.fromLTRB(0, 0, 1920, 1040)
        : _work;
    final ax = _anchor.dx.round();
    final ay = _anchor.dy.round();
    var x = ax;
    var y = ay + 10;
    if (x + w > work.right - 8) x = work.right.round() - w - 8;
    if (x < work.left + 8) x = work.left.round() + 8;
    if (y + h > work.bottom - 8) y = ay - 24 - h;
    if (y < work.top + 8) y = work.top.round() + 8;
    if (y + h > work.bottom - 8) {
      h = work.bottom.round() - y - 8;
      if (h < 100) h = 100;
    }
    panelW = w;
    panelH = h;
    panelX = x;
    panelY = y;
    final first = !_panelWindowShown;
    _panelWindowShown = true;
    if (first) {
      await WindowControl.showPanel(x, y, w, h);
    } else {
      await WindowControl.movePanel(x, y, w, h);
    }
    if (mode != AppMode.panel || page == PanelPage.hidden) return;
    host.send('panelBounds', {'x': x, 'y': y, 'w': w, 'h': h, 'visible': true});
    _notify();
  }

  // ------------------------------------------------------------------ panel: closing

  /// Panel asks the host to close (Esc on menu, commit, menu actions).
  Future<void> _closePanelToHost() async {
    if (mode != AppMode.panel) return;
    _gen++;
    _panelWindowShown = false;
    page = PanelPage.hidden;
    expr = '';
    host.send('panelClosed');
    await _exitPanelToResume();
  }

  Future<void> _closePanelForAction(Future<void> Function() then) async {
    if (mode != AppMode.panel) return;
    _gen++;
    _resumeMode = null;
    _panelWindowShown = false;
    page = PanelPage.hidden;
    expr = '';
    host.send('panelClosed');
    mode = AppMode.hidden;
    _notify();
    await WindowControl.hide();
    await then();
  }

  Future<void> _commitAndClose(String text) async {
    if (mode != AppMode.panel) return;
    final resume = _resumeMode;
    _resumeMode = null;
    _gen++;
    _panelWindowShown = false;
    page = PanelPage.hidden;
    expr = '';
    host.send('panelClosed');
    if (resume == AppMode.ai || resume == AppMode.settings) {
      mode = resume!;
      _notify();
      await WindowControl.showNormal(
        w: resume == AppMode.ai ? 560 : 548,
        h: resume == AppMode.ai ? 640 : 624,
        center: false,
        taskbar: resume == AppMode.settings,
        activate: false,
      );
      if (resume == AppMode.ai && aiScreen == AiScreen.web) {
        syncWebViewBounds(_lastWebBounds, _lastWebDpr);
      }
    } else {
      mode = AppMode.hidden;
      _notify();
      await WindowControl.hide();
    }
    host.send('commit', {'text': text});
  }

  // ------------------------------------------------------------------ AI window

  void _focusAskSoon() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!_disposed && mode == AppMode.ai && aiScreen == AiScreen.chat && !aiBusy) {
        askFocus.requestFocus();
      }
    });
  }

  Future<AiConfig?> _fetchAiConfig() async {
    try {
      final r = await host.request('getAiConfig');
      return AiConfig.from(r);
    } catch (_) {
      return null;
    }
  }

  Future<void> _openAiWindow() async {
    _resumeMode = null;
    aiConfig = await _fetchAiConfig() ?? AiConfig();
    final last = aiConfig.provider.trim().isEmpty ? 'openrouter' : aiConfig.provider;
    if (last == 'openrouter' || last == 'custom') {
      aiProvider = last;
    }
    if (aiConfig.hasProviderConfig(aiProvider)) {
      aiEnterChatDirect();
    } else {
      aiScreen = AiScreen.providers;
    }
    mode = AppMode.ai;
    _notify();
    await WindowControl.showNormal(w: 560, h: 640, center: true, taskbar: false, activate: true);
    if (mode != AppMode.ai) return;
    if (aiScreen == AiScreen.chat) _focusAskSoon();
    if (aiScreen == AiScreen.web) syncWebViewBounds(_lastWebBounds, _lastWebDpr);
  }

  void _saveAiConfig() {
    host.request('saveAiConfig', aiConfig.toMap()).then((r) {
      aiConfig = AiConfig.from(r);
    }).catchError((_) {});
  }

  void aiEnterChatDirect() {
    aiConfig.provider = aiProvider;
    _saveAiConfig();
    if (aiHistory.isEmpty) {
      aiNewChat();
    }
    aiScreen = AiScreen.chat;
    _notify();
    _focusAskSoon();
  }

  void aiChooseProvider(String p) {
    aiProvider = p;
    if (aiConfig.hasProviderConfig(p)) {
      aiEnterChatDirect();
    } else {
      aiShowSetup();
    }
  }

  void aiShowProviders() {
    aiScreen = AiScreen.providers;
    _notify();
  }

  void aiShowSetup() {
    aiSetupError = '';
    if (aiProvider == 'custom') {
      setupUrlCtrl.text = aiConfig.customUrl.trim().isEmpty
          ? 'https://api.openai.com/v1'
          : aiConfig.customUrl;
      setupKeyCtrl.text = aiConfig.customKey;
      setupModelCtrl.text =
          aiConfig.customModel.trim().isEmpty ? 'gpt-4o-mini' : aiConfig.customModel;
    } else {
      setupKeyCtrl.text = aiConfig.openRouterKey;
      setupModelCtrl.text = aiConfig.openRouterModel.trim().isEmpty
          ? 'openai/gpt-4o-mini'
          : aiConfig.openRouterModel;
    }
    aiScreen = AiScreen.setup;
    _notify();
  }

  Future<void> aiStartChat() async {
    if (aiProvider == 'custom') {
      aiConfig.customUrl = setupUrlCtrl.text.trim();
      aiConfig.customKey = setupKeyCtrl.text.trim();
      aiConfig.customModel = setupModelCtrl.text.trim();
      if (aiConfig.customUrl.isEmpty) {
        aiSetupError = '请填写接口地址。';
        _notify();
        return;
      }
    } else {
      aiConfig.openRouterKey = setupKeyCtrl.text.trim();
      aiConfig.openRouterModel = setupModelCtrl.text.trim();
      if (aiConfig.openRouterKey.isEmpty) {
        aiSetupError = '请填写 OpenRouter 的 API Key。\n可点击下方链接打开 OpenRouter Keys 页面创建。';
        _notify();
        return;
      }
    }
    if (setupModelCtrl.text.trim().isEmpty) {
      aiSetupError = '请填写模型名称。';
      _notify();
      return;
    }
    aiConfig.provider = aiProvider;
    aiSetupError = '';
    _saveAiConfig();
    if (aiHistory.isEmpty) {
      aiNewChat();
    }
    aiScreen = AiScreen.chat;
    _notify();
    _focusAskSoon();
  }

  void aiNewChat() {
    if (aiBusy) return;
    aiHistory.clear();
    aiTranscript.clear();
    aiTranscript.add(ChatEntry.system('已开始新对话。'));
    aiStatus = 'Enter 发送 · Shift+Enter 换行';
    _notify();
    _focusAskSoon();
  }

  void _trimHistory() {
    while (aiHistory.length > 16) {
      aiHistory.removeAt(0);
    }
  }

  Future<void> aiSendQuestion() async {
    if (aiBusy) return;
    final q = askCtrl.text.trim();
    if (q.isEmpty) return;
    if (aiHistory.isEmpty) aiTranscript.clear();
    askCtrl.clear();
    aiTranscript.add(ChatEntry.user(q));
    aiHistory.add(AiMsg('user', q));
    _trimHistory();
    aiBusy = true;
    aiStatus = '正在思考…';
    _notify();
    final provider = aiProvider;
    try {
      final payload = jsonEncode(aiHistory.map((m) => {'role': m.role, 'content': m.content}).toList());
      final r = await host.request('aiAsk', {'provider': provider, 'messages': payload});
      final text = (r['text']?.toString() ?? '').trim();
      final answer = text.isEmpty ? '（没有返回内容）' : text;
      aiHistory.add(AiMsg('assistant', answer));
      _trimHistory();
      aiTranscript.add(ChatEntry.assistant(provider, answer));
      aiStatus = '完成 · Enter 继续提问';
    } catch (e) {
      aiTranscript.add(ChatEntry.error(friendlyError(e)));
      aiStatus = '请求失败，可修改后重试';
    } finally {
      aiBusy = false;
      _notify();
      _focusAskSoon();
    }
  }

  void aiOpenExternal(String url) {
    host.send('action', {'name': 'openUrl', 'arg': url});
  }

  void aiOpenDoubao() {
    aiScreen = AiScreen.web;
    aiWebError = '';
    aiWebLoading = true;
    _notify();
    _initWebView();
  }

  void aiWebBack() {
    _webNavLoadingSeen = false;
    _hideWebNow();
    aiScreen = AiScreen.providers;
    aiWebError = '';
    _notify();
  }

  void aiReloadDoubao() {
    if (_webview != null) {
      aiWebError = '';
      aiWebLoading = true;
      _notify();
      _webview!.reload().catchError((_) {});
      syncWebViewBounds(_lastWebBounds, _lastWebDpr);
    } else if (!_webInitStarted) {
      aiWebError = '';
      aiWebLoading = true;
      _notify();
      _initWebView();
    }
  }

  Future<String> _resolveUserDataFolder() async {
    var dir = '';
    try {
      final r = await host.request('getSettings');
      dir = r['dataDir']?.toString() ?? '';
    } catch (_) {}
    if (dir.isEmpty) {
      final local = Platform.environment['LOCALAPPDATA'] ?? '';
      if (local.isNotEmpty) dir = '$local\\BingKeyboardVMode';
    }
    if (dir.isEmpty) return 'WebView2';
    return '$dir\\WebView2';
  }

  Future<void> _initWebView() async {
    if (_webInitStarted || _webview != null) return;
    _webInitStarted = true;
    try {
      final userData = await _resolveUserDataFolder();
      final wv = await WebviewWindow.create(
        configuration: CreateConfiguration(
          windowWidth: 560,
          windowHeight: 584,
          windowPosX: 0,
          windowPosY: 0,
          useWindowPositionAndSize: true,
          openHidden: true,
          title: '豆包',
          titleBar: const TitleBarOptions(
            showNavigation: false,
            showReload: false,
            showTitle: false,
            showHost: false,
          ),
          windows: WindowsWebviewOptions(userDataFolder: userData),
        ),
      );
      _webview = wv;
      final viewHwnd = await WindowControl.viewHwnd();
      final wh = wv.nativeWindowHandle;
      if (viewHwnd != 0 && wh != 0) {
        NativeWin.reparentAsChild(wh, viewHwnd);
        _webReparented = true;
      }
      wv.navigationState.addListener(_onWebNav);
      _webErrorSub = wv.onLoadError.listen((e) {
        if (_disposed || mode != AppMode.ai) return;
        aiWebError = '豆包网页加载失败（${e.kind.name}），请检查网络后重试。';
        aiWebLoading = false;
        _notify();
        _hideWebNow();
      });
      _webNavLoadingSeen = false;
      await wv.launch('https://www.doubao.com/');
      if (_disposed) return;
      if (mode == AppMode.ai && aiScreen == AiScreen.web && aiWebError.isEmpty) {
        aiWebLoading = true;
        _notify();
        syncWebViewBounds(_lastWebBounds, _lastWebDpr);
      }
    } catch (e) {
      _webInitStarted = false;
      _webview = null;
      if (_disposed) return;
      aiWebError = '无法加载内置网页：${friendlyError(e)}';
      aiWebLoading = false;
      if (mode == AppMode.ai) _notify();
    }
  }

  void _onWebNav() {
    if (_disposed) return;
    final wv = _webview;
    if (wv == null) return;
    final st = wv.navigationState.value;
    if (st.isLoading) {
      _webNavLoadingSeen = true;
    } else if (aiWebLoading && mode == AppMode.ai && aiScreen == AiScreen.web && aiWebError.isEmpty) {
      // First content painted (or loading finished): reveal the native page.
      if (_webNavLoadingSeen || (st.url != null && st.url!.isNotEmpty)) {
        _webNavLoadingSeen = false;
        aiWebLoading = false;
        _notify();
        syncWebViewBounds(_lastWebBounds, _lastWebDpr);
      }
    }
  }

  /// Called by the Doubao pane after layout, with bounds in Flutter-view logical pixels.
  void syncWebViewBounds(Rect bounds, double dpr) {
    _lastWebBounds = bounds;
    _lastWebDpr = dpr;
    final wv = _webview;
    if (wv == null || !_webReparented) return;
    final hwnd = wv.nativeWindowHandle;
    if (hwnd == 0) return;
    final visible = mode == AppMode.ai &&
        aiScreen == AiScreen.web &&
        aiWebError.isEmpty &&
        !aiWebLoading;
    if (!visible) {
      NativeWin.show(hwnd, false);
      return;
    }
    NativeWin.setChildBounds(
      hwnd,
      (bounds.left * dpr).round(),
      (bounds.top * dpr).round(),
      (bounds.width * dpr).round(),
      (bounds.height * dpr).round(),
      true,
    );
  }

  void _hideWebNow() {
    final wv = _webview;
    if (wv == null) return;
    final hwnd = wv.nativeWindowHandle;
    if (hwnd != 0) NativeWin.show(hwnd, false);
  }

  void hideWebView() {
    _hideWebNow();
  }

  // ------------------------------------------------------------------ settings window

  void _applySettings(Map<String, dynamic> r) {
    setEnabled = r['enabled'] == true;
    setAutoStart = r['autoStart'] == true;
    setShowRmb = r['showRmb'] == true;
    setShowExpr = r['showExpr'] == true;
    dataDir = r['dataDir']?.toString() ?? '';
    final rawRates = r['rates'];
    final map = <String, double>{};
    if (rawRates is Map) {
      rawRates.forEach((k, v) {
        final code = k.toString().trim().toUpperCase();
        if (code.isEmpty || code == 'CNY' || v is! num) return;
        if (v <= 0) return;
        map[code] = v.toDouble();
      });
    }
    final keys = map.keys.toList()..sort();
    ratesCtrl.text = keys.map((k) {
      final v = map[k]!;
      final s = v == v.truncateToDouble() ? v.toInt().toString() : v.toString();
      return '$k=$s';
    }).join('\n');
    final ps = (r['phrases'] as List?) ?? const [];
    phrasesCtrl.text = ps.map((e) => e.toString()).join('\n');
    saveStatus = '';
  }

  Future<void> _openSettingsWindow() async {
    _resumeMode = null;
    try {
      final r = await host.request('getSettings');
      _applySettings(r);
    } catch (_) {}
    mode = AppMode.settings;
    _notify();
    await WindowControl.showNormal(w: 548, h: 624, center: true, taskbar: true, activate: true);
  }

  Future<void> saveSettings() async {
    final rates = <String, dynamic>{'CNY': 1.0};
    final text = ratesCtrl.text.replaceAll('\r\n', '\n').replaceAll('\r', '\n');
    for (final raw in text.split('\n')) {
      final line = raw.trim();
      if (line.isEmpty) continue;
      var eq = line.indexOf('=');
      if (eq <= 0) eq = line.indexOf('：');
      if (eq <= 0) eq = line.indexOf(':');
      if (eq <= 0) continue;
      final code = line.substring(0, eq).trim().toUpperCase();
      final numStr = line.substring(eq + 1).trim();
      final v = double.tryParse(numStr);
      if (code.isEmpty || v == null || v <= 0) continue;
      rates[code] = v;
    }
    final phrases = phrasesCtrl.text
        .replaceAll('\r\n', '\n')
        .replaceAll('\r', '\n')
        .split('\n')
        .map((s) => s.trim())
        .where((s) => s.isNotEmpty)
        .toList();
    try {
      final r = await host.request('saveSettings', {
        'enabled': setEnabled,
        'autoStart': setAutoStart,
        'showRmb': setShowRmb,
        'showExpr': setShowExpr,
        'rates': rates,
        'phrases': phrases,
      });
      _applySettings(r);
      saveStatus = '已保存并立即生效 ✓';
      _notify();
    } catch (e) {
      saveStatus = '保存失败：${friendlyError(e)}';
      _notify();
    }
  }

  Future<void> closeNormalWindow() async {
    if (mode != AppMode.ai && mode != AppMode.settings) return;
    _resumeMode = null;
    mode = AppMode.hidden;
    _notify();
    _hideWebNow();
    await WindowControl.hide();
  }

  void openDataDir() {
    host.send('action', {'name': 'openDataDir'});
  }

  void exitApp() {
    host.send('action', {'name': 'exitApp'});
  }

  void setEnabledChanged(bool v) {
    setEnabled = v;
    _notify();
  }

  void setAutoStartChanged(bool v) {
    setAutoStart = v;
    _notify();
  }

  void setShowRmbChanged(bool v) {
    setShowRmb = v;
    _notify();
  }

  void setShowExprChanged(bool v) {
    setShowExpr = v;
    _notify();
  }
}
