#include "flutter_window.h"

#include <flutter/standard_method_codec.h>
#include <windows.h>
#include <dwmapi.h>

#include <algorithm>
#include <cmath>
#include <optional>
#include <string>

#include "flutter/generated_plugin_registrant.h"

namespace {

int IntArg(const flutter::EncodableMap& args, const char* key, int def = 0) {
  auto it = args.find(flutter::EncodableValue(key));
  if (it == args.end()) return def;
  if (auto i = std::get_if<int32_t>(&it->second)) return *i;
  if (auto i = std::get_if<int64_t>(&it->second)) return static_cast<int>(*i);
  if (auto d = std::get_if<double>(&it->second)) return static_cast<int>(std::lround(*d));
  return def;
}

bool BoolArg(const flutter::EncodableMap& args, const char* key, bool def = false) {
  auto it = args.find(flutter::EncodableValue(key));
  if (it == args.end()) return def;
  if (auto b = std::get_if<bool>(&it->second)) return *b;
  return def;
}

double ScaleOf(HWND hwnd) {
  UINT dpi = 96;
  HMODULE user32 = GetModuleHandleW(L"user32.dll");
  if (user32) {
    typedef UINT(WINAPI * GetDpiForWindowFn)(HWND);
    auto fn = reinterpret_cast<GetDpiForWindowFn>(GetProcAddress(user32, "GetDpiForWindow"));
    if (fn) dpi = fn(hwnd);
  }
  if (dpi == 0) dpi = 96;
  return dpi / 96.0;
}

void EnableRoundedCorners(HWND hwnd) {
  // DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2 (Windows 11)
  DWORD pref = 2;
  DwmSetWindowAttribute(hwnd, 33, &pref, sizeof(pref));
}

}  // namespace

FlutterWindow::FlutterWindow(const flutter::DartProject& project)
    : project_(project) {}

FlutterWindow::~FlutterWindow() {}

bool FlutterWindow::OnCreate() {
  if (!Win32Window::OnCreate()) {
    return false;
  }

  RECT frame = GetClientArea();

  flutter_controller_ = std::make_unique<flutter::FlutterViewController>(
      frame.right - frame.left, frame.bottom - frame.top, project_);
  if (!flutter_controller_->engine() || !flutter_controller_->view()) {
    return false;
  }
  RegisterPlugins(flutter_controller_->engine());
  SetChildContent(flutter_controller_->view()->GetNativeWindow());
  EnableRoundedCorners(GetHandle());

  window_channel_ =
      std::make_unique<flutter::MethodChannel<flutter::EncodableValue>>(
          flutter_controller_->engine()->messenger(), "vmode/window",
          &flutter::StandardMethodCodec::GetInstance());
  window_channel_->SetMethodCallHandler(
      [this](const flutter::MethodCall<flutter::EncodableValue>& call,
             std::unique_ptr<flutter::MethodResult<flutter::EncodableValue>> result) {
        HandleWindowCall(call, std::move(result));
      });

  // Keep the window hidden until the host asks for the panel / AI / settings window.
  // (No Show() on first frame: this is a background resident app.)
  return true;
}

void FlutterWindow::OnDestroy() {
  window_channel_.reset();
  if (flutter_controller_) {
    flutter_controller_ = nullptr;
  }
  Win32Window::OnDestroy();
}

void FlutterWindow::ApplyPanelStyle(bool topmost) {
  HWND hwnd = GetHandle();
  LONG_PTR ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
  ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
  ex &= ~WS_EX_APPWINDOW;
  if (topmost)
    ex |= WS_EX_TOPMOST;
  else
    ex &= ~WS_EX_TOPMOST;
  SetWindowLongPtr(hwnd, GWL_EXSTYLE, ex);
  LONG_PTR style = GetWindowLongPtr(hwnd, GWL_STYLE);
  style = (style & ~WS_OVERLAPPEDWINDOW) | WS_POPUP;
  SetWindowLongPtr(hwnd, GWL_STYLE, style);
  panel_mode_ = true;
}

void FlutterWindow::ApplyNormalStyle(bool taskbar) {
  HWND hwnd = GetHandle();
  LONG_PTR ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
  ex &= ~(WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_APPWINDOW);
  ex |= taskbar ? WS_EX_APPWINDOW : WS_EX_TOOLWINDOW;
  SetWindowLongPtr(hwnd, GWL_EXSTYLE, ex);
  LONG_PTR style = GetWindowLongPtr(hwnd, GWL_STYLE);
  style = (style & ~WS_OVERLAPPEDWINDOW) | WS_POPUP;
  SetWindowLongPtr(hwnd, GWL_STYLE, style);
  EnableRoundedCorners(hwnd);
  panel_mode_ = false;
}

void FlutterWindow::SetRoundRegion(int w, int h, int radius) {
  HRGN rgn = CreateRoundRectRgn(0, 0, w + 1, h + 1, radius * 2, radius * 2);
  SetWindowRgn(GetHandle(), rgn, TRUE);
}

void FlutterWindow::ShowPanelAt(int x, int y, int w, int h, bool activate) {
  HWND hwnd = GetHandle();
  double scale = ScaleOf(hwnd);
  // Logical (96-dpi) coordinates -> physical pixels.
  int px = static_cast<int>(std::lround(x * scale));
  int py = static_cast<int>(std::lround(y * scale));
  int pw = static_cast<int>(std::lround(w * scale));
  int ph = static_cast<int>(std::lround(h * scale));
  if (pw < 40) pw = 40;
  if (ph < 40) ph = 40;
  ApplyPanelStyle(true);
  SetRoundRegion(pw, ph, static_cast<int>(std::lround(12 * scale)));
  UINT flags = SWP_NOACTIVATE | SWP_SHOWWINDOW;
  HWND after = HWND_TOPMOST;
  ShowWindow(hwnd, SW_SHOWNOACTIVATE);
  SetWindowPos(hwnd, after, px, py, pw, ph, flags);
  if (activate) {
    ShowWindow(hwnd, SW_SHOW);
    SetForegroundWindow(hwnd);
  }
}

void FlutterWindow::HandleWindowCall(
    const flutter::MethodCall<flutter::EncodableValue>& call,
    std::unique_ptr<flutter::MethodResult<flutter::EncodableValue>> result) {
  HWND hwnd = GetHandle();
  const std::string& method = call.method_name();
  const flutter::EncodableMap* args = nullptr;
  if (call.arguments() && std::holds_alternative<flutter::EncodableMap>(*call.arguments())) {
    args = &std::get<flutter::EncodableMap>(*call.arguments());
  }
  flutter::EncodableMap empty;
  if (!args) args = &empty;
  double scale = ScaleOf(hwnd);

  if (method == "showPanel") {
    ShowPanelAt(IntArg(*args, "x"), IntArg(*args, "y"), IntArg(*args, "w"),
                IntArg(*args, "h"), BoolArg(*args, "activate", false));
    result->Success();
  } else if (method == "movePanel") {
    int x = IntArg(*args, "x"), y = IntArg(*args, "y");
    int w = IntArg(*args, "w"), h = IntArg(*args, "h");
    int px = static_cast<int>(std::lround(x * scale));
    int py = static_cast<int>(std::lround(y * scale));
    int pw = static_cast<int>(std::lround(w * scale));
    int ph = static_cast<int>(std::lround(h * scale));
    SetRoundRegion(pw, ph, static_cast<int>(std::lround(12 * scale)));
    SetWindowPos(hwnd, HWND_TOPMOST, px, py, pw, ph,
                 SWP_NOACTIVATE | SWP_SHOWWINDOW);
    result->Success();
  } else if (method == "hide") {
    ShowWindow(hwnd, SW_HIDE);
    result->Success();
  } else if (method == "showNormal") {
    int w = IntArg(*args, "w", 560), h = IntArg(*args, "h", 640);
    bool center = BoolArg(*args, "center", true);
    bool taskbar = BoolArg(*args, "taskbar", false);
    int pw = static_cast<int>(std::lround(w * scale));
    int ph = static_cast<int>(std::lround(h * scale));
    ApplyNormalStyle(taskbar);
    SetRoundRegion(pw, ph, static_cast<int>(std::lround(12 * scale)));
    int px = 0, py = 0;
    if (center) {
      POINT cur;
      GetCursorPos(&cur);
      HMONITOR mon = MonitorFromPoint(cur, MONITOR_DEFAULTTONEAREST);
      MONITORINFO mi;
      mi.cbSize = sizeof(mi);
      if (GetMonitorInfo(mon, &mi)) {
        px = mi.rcWork.left + (mi.rcWork.right - mi.rcWork.left - pw) / 2;
        py = mi.rcWork.top + (mi.rcWork.bottom - mi.rcWork.top - ph) / 2;
      }
    } else {
      RECT r;
      GetWindowRect(hwnd, &r);
      px = r.left;
      py = r.top;
    }
    // Raise the window above the current foreground window even when this process
    // does not own the foreground (background launch / foreground lock). Going through
    // topmost and back to non-topmost puts us on top without staying always-on-top.
    SetWindowPos(hwnd, HWND_TOPMOST, px, py, pw, ph, SWP_SHOWWINDOW);
    ShowWindow(hwnd, SW_SHOW);
    SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0,
                 SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    BringWindowToTop(hwnd);
    SetForegroundWindow(hwnd);
    SetFocus(hwnd);
    result->Success();
  } else if (method == "resize") {
    int w = IntArg(*args, "w"), h = IntArg(*args, "h");
    bool recenter = BoolArg(*args, "recenter", false);
    int pw = static_cast<int>(std::lround(w * scale));
    int ph = static_cast<int>(std::lround(h * scale));
    RECT r;
    GetWindowRect(hwnd, &r);
    int px = r.left, py = r.top;
    if (recenter) {
      HMONITOR mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
      MONITORINFO mi;
      mi.cbSize = sizeof(mi);
      if (GetMonitorInfo(mon, &mi)) {
        px = mi.rcWork.left + (mi.rcWork.right - mi.rcWork.left - pw) / 2;
        py = mi.rcWork.top + (mi.rcWork.bottom - mi.rcWork.top - ph) / 2;
      }
    }
    SetRoundRegion(pw, ph, static_cast<int>(std::lround(12 * scale)));
    SetWindowPos(hwnd, nullptr, px, py, pw, ph, SWP_NOZORDER | SWP_NOACTIVATE);
    result->Success();
  } else if (method == "setTopMost") {
    bool top = BoolArg(*args, "top", false);
    SetWindowPos(hwnd, top ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0,
                 SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    result->Success();
  } else if (method == "activate") {
    SetForegroundWindow(hwnd);
    BringWindowToTop(hwnd);
    SetFocus(hwnd);
    result->Success();
  } else if (method == "drag") {
    ReleaseCapture();
    SendMessage(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, 0);
    result->Success();
  } else if (method == "minimize") {
    ShowWindow(hwnd, SW_MINIMIZE);
    result->Success();
  } else if (method == "quit") {
    PostQuitMessage(0);
    result->Success();
  } else if (method == "viewHwnd") {
    auto view = flutter_controller_ ? flutter_controller_->view() : nullptr;
    int64_t handle = view ? reinterpret_cast<int64_t>(view->GetNativeWindow()) : 0;
    result->Success(flutter::EncodableValue(handle));
  } else if (method == "fg") {
    // Foreground window info (diagnostics only)
    result->Success(flutter::EncodableValue(static_cast<int>(
        reinterpret_cast<intptr_t>(GetForegroundWindow()))));
  } else {
    result->NotImplemented();
  }
}

LRESULT
FlutterWindow::MessageHandler(HWND hwnd, UINT const message,
                              WPARAM const wparam,
                              LPARAM const lparam) noexcept {
  if (flutter_controller_) {
    std::optional<LRESULT> result =
        flutter_controller_->HandleTopLevelWindowProc(hwnd, message, wparam,
                                                      lparam);
    if (result) {
      return *result;
    }
  }

  switch (message) {
    case WM_FONTCHANGE:
      flutter_controller_->engine()->ReloadSystemFonts();
      break;
    case WM_CLOSE:
      // Closing a window only hides it; the host decides when to quit.
      if (!panel_mode_) {
        ShowWindow(hwnd, SW_HIDE);
        return 0;
      }
      break;
  }

  return Win32Window::MessageHandler(hwnd, message, wparam, lparam);
}
