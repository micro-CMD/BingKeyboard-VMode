import 'dart:async';
import 'dart:convert';
import 'dart:ffi';
import 'dart:io';

import 'package:flutter/services.dart';

/// Newline-delimited JSON client for the C# host bridge (VModeHost.exe).
class HostClient {
  HostClient({this.port});

  final int? port;
  Socket? _socket;
  StreamSubscription<String>? _sub;
  int _nextId = 1;
  final Map<int, Completer<Map<String, dynamic>>> _pending = {};
  void Function(String ev, Map<String, dynamic> data)? onEvent;
  void Function(bool connected)? onConnectionChanged;

  bool _disposed = false;
  bool _everConnected = false;
  bool _connecting = false;
  int _failCount = 0;

  bool get connected => _socket != null;

  int? _readPortFile() {
    try {
      final local = Platform.environment['LOCALAPPDATA'] ?? '';
      if (local.isEmpty) return null;
      final f = File('$local\\BingKeyboardVMode\\ui.port');
      if (!f.existsSync()) return null;
      return int.tryParse(f.readAsStringSync().trim());
    } catch (_) {
      return null;
    }
  }

  Future<void> start() async {
    _connectLoop();
  }

  Future<void> _connectLoop() async {
    if (_connecting) return;
    _connecting = true;
    while (!_disposed && _socket == null) {
      final p = port ?? _readPortFile();
      if (p != null && p > 0) {
        try {
          final s = await Socket.connect('127.0.0.1', p, timeout: const Duration(milliseconds: 800));
          if (_disposed) {
            s.destroy();
            break;
          }
          _socket = s;
          _everConnected = true;
          _failCount = 0;
          try {
            s.setOption(SocketOption.tcpNoDelay, true);
          } catch (_) {}
          _sub = s
              .cast<List<int>>()
              .transform(const Utf8Decoder(allowMalformed: true))
              .transform(const LineSplitter())
              .listen(_onLine, onDone: _onDone, onError: (_) => _onDone(), cancelOnError: false);
          onConnectionChanged?.call(true);
          _connecting = false;
          return;
        } catch (_) {
          _failCount++;
          if (!_everConnected && _failCount > 75) {
            // The host never showed up: do not linger as an invisible process.
            exit(0);
          }
        }
      }
      await Future.delayed(const Duration(milliseconds: 300));
    }
    _connecting = false;
  }

  void _onDone() {
    if (_socket == null) return;
    _socket = null;
    _sub?.cancel();
    _sub = null;
    for (final c in _pending.values) {
      if (!c.isCompleted) c.completeError(Exception('与宿主的连接已断开'));
    }
    _pending.clear();
    onConnectionChanged?.call(false);
    if (!_disposed) _connectLoop();
  }

  void _onLine(String line) {
    if (line.trim().isEmpty) return;
    Map<String, dynamic> m;
    try {
      final v = jsonDecode(line);
      if (v is! Map) return;
      m = v.cast<String, dynamic>();
    } catch (_) {
      return;
    }
    final ev = m['ev']?.toString();
    if (ev == 'reply') {
      final id = (m['id'] as num?)?.toInt() ?? 0;
      final c = _pending.remove(id);
      if (c != null && !c.isCompleted) {
        if (m['ok'] == true) {
          c.complete((m['data'] as Map?)?.cast<String, dynamic>() ?? <String, dynamic>{});
        } else {
          c.completeError(Exception(m['error']?.toString() ?? '请求失败'));
        }
      }
      return;
    }
    if (ev != null) onEvent?.call(ev, m);
  }

  void _write(Map<String, dynamic> msg) {
    final s = _socket;
    if (s == null) return;
    try {
      s.add(utf8.encode(jsonEncode(msg) + '\n'));
    } catch (_) {}
  }

  /// Fire-and-forget command (no reply expected).
  void send(String cmd, [Map<String, dynamic> args = const {}]) {
    _write({'cmd': cmd, 'id': _nextId++, ...args});
  }

  /// Command with a reply. Completes with the reply `data` map.
  Future<Map<String, dynamic>> request(String cmd, [Map<String, dynamic> args = const {}]) {
    if (_socket == null) {
      return Future.error(Exception('尚未连接到宿主'));
    }
    final id = _nextId++;
    final c = Completer<Map<String, dynamic>>();
    _pending[id] = c;
    _write({'cmd': cmd, 'id': id, ...args});
    return c.future;
  }

  void dispose() {
    _disposed = true;
    try {
      _sub?.cancel();
    } catch (_) {}
    try {
      _socket?.destroy();
    } catch (_) {}
    _socket = null;
  }
}

/// Window-mode control implemented in the C++ runner (vmode/window channel).
class WindowControl {
  static const MethodChannel _ch = MethodChannel('vmode/window');

  static Future<void> showPanel(int x, int y, int w, int h) async {
    try {
      await _ch.invokeMethod('showPanel', {'x': x, 'y': y, 'w': w, 'h': h, 'activate': false});
    } catch (_) {}
  }

  static Future<void> movePanel(int x, int y, int w, int h) async {
    try {
      await _ch.invokeMethod('movePanel', {'x': x, 'y': y, 'w': w, 'h': h});
    } catch (_) {}
  }

  static Future<void> hide() async {
    try {
      await _ch.invokeMethod('hide');
    } catch (_) {}
  }

  static Future<void> showNormal({
    required int w,
    required int h,
    bool center = true,
    bool taskbar = false,
    bool activate = true,
  }) async {
    try {
      await _ch.invokeMethod('showNormal', {
        'w': w,
        'h': h,
        'center': center,
        'taskbar': taskbar,
        'activate': activate,
      });
    } catch (_) {}
  }

  static Future<void> drag() async {
    try {
      await _ch.invokeMethod('drag');
    } catch (_) {}
  }

  static Future<void> quit() async {
    try {
      await _ch.invokeMethod('quit');
    } catch (_) {}
  }

  static Future<int> viewHwnd() async {
    try {
      return await _ch.invokeMethod<int>('viewHwnd') ?? 0;
    } catch (_) {
      return 0;
    }
  }
}

/// Minimal user32 FFI helpers used to host the WebView2 window inside the Flutter window.
class NativeWin {
  static final DynamicLibrary _user32 = DynamicLibrary.open('user32.dll');

  static final int Function(int, int) _setParent =
      _user32.lookupFunction<IntPtr Function(IntPtr, IntPtr), int Function(int, int)>('SetParent');

  static final int Function(int, int, int) _setWindowLongPtr = _user32
      .lookupFunction<IntPtr Function(IntPtr, Int32, IntPtr), int Function(int, int, int)>('SetWindowLongPtrW');

  static final int Function(int, int) _getWindowLongPtr = _user32
      .lookupFunction<IntPtr Function(IntPtr, Int32), int Function(int, int)>('GetWindowLongPtrW');

  static final int Function(int, int, int, int, int, int, int) _setWindowPos = _user32.lookupFunction<
      Int32 Function(IntPtr, IntPtr, Int32, Int32, Int32, Int32, Uint32),
      int Function(int, int, int, int, int, int, int)>('SetWindowPos');

  static final int Function(int, int) _showWindow =
      _user32.lookupFunction<Int32 Function(IntPtr, Int32), int Function(int, int)>('ShowWindow');

  static const int gwlexStyle = -20;
  static const int gwlStyle = -16;
  static const int wsChild = 0x40000000;
  static const int wsVisible = 0x10000000;
  static const int wsClipChildren = 0x02000000;
  static const int wsClipSiblings = 0x04000000;
  static const int wsPopup = 0x80000000;
  static const int wsExAppWindow = 0x00040000;
  static const int wsExToolWindow = 0x00000080;
  static const int wsExWindowEdge = 0x00000100;
  static const int wsExClientEdge = 0x00000200;
  static const int wsExDlgModalFrame = 0x00000001;
  static const int wsExNoActivate = 0x08000000;
  static const int hwndTop = 0;
  static const int swpNoSize = 0x0001;
  static const int swpNoMove = 0x0002;
  static const int swpNoZOrder = 0x0004;
  static const int swpNoActivate = 0x0010;
  static const int swpFrameChanged = 0x0020;
  static const int swpShowWindow = 0x0040;
  static const int swHide = 0;
  static const int swShow = 5;

  /// Turns the plugin's top-level browser window into a borderless child of [parent].
  static void reparentAsChild(int hwnd, int parent) {
    if (hwnd == 0 || parent == 0) return;
    _setParent(hwnd, parent);
    final ex = _getWindowLongPtr(hwnd, gwlexStyle);
    final newEx = ex & ~(wsExAppWindow | wsExToolWindow | wsExWindowEdge | wsExClientEdge | wsExDlgModalFrame | wsExNoActivate);
    _setWindowLongPtr(hwnd, gwlexStyle, newEx);
    final style = _getWindowLongPtr(hwnd, gwlStyle);
    const wsCaption = 0x00C00000;
    const wsThickFrame = 0x00040000;
    const wsSysMenu = 0x00080000;
    const wsMinimizeBox = 0x00020000;
    const wsMaximizeBox = 0x00010000;
    final newStyle = (style &
            ~(wsPopup |
                wsCaption |
                wsThickFrame |
                wsSysMenu |
                wsMinimizeBox |
                wsMaximizeBox)) |
        wsChild |
        wsClipChildren |
        wsClipSiblings |
        wsVisible;
    _setWindowLongPtr(hwnd, gwlStyle, newStyle);
    _setWindowPos(hwnd, hwndTop, 0, 0, 100, 100, swpNoActivate | swpFrameChanged);
  }

  /// Positions the child browser window (physical pixels relative to its parent's client area).
  static void setChildBounds(int hwnd, int x, int y, int w, int h, bool visible) {
    if (hwnd == 0) return;
    if (w < 1) w = 1;
    if (h < 1) h = 1;
    _setWindowPos(hwnd, hwndTop, x, y, w, h, swpNoActivate | (visible ? swpShowWindow : 0));
  }

  static void show(int hwnd, bool visible) {
    if (hwnd == 0) return;
    _showWindow(hwnd, visible ? swShow : swHide);
  }
}
