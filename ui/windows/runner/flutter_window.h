#ifndef RUNNER_FLUTTER_WINDOW_H_
#define RUNNER_FLUTTER_WINDOW_H_

#include <flutter/dart_project.h>
#include <flutter/encodable_value.h>
#include <flutter/flutter_view_controller.h>
#include <flutter/method_channel.h>
#include <flutter/standard_method_codec.h>

#include <memory>

#include "win32_window.h"

// A borderless, hidden-at-start window hosting the Flutter view.
// Visibility / geometry / z-order are driven from Dart through the
// "vmode/window" method channel (panel popup vs. normal AI/settings window).
class FlutterWindow : public Win32Window {
 public:
  explicit FlutterWindow(const flutter::DartProject& project);
  virtual ~FlutterWindow();

 protected:
  bool OnCreate() override;
  void OnDestroy() override;
  LRESULT MessageHandler(HWND window, UINT const message, WPARAM const wparam,
                         LPARAM const lparam) noexcept override;

 private:
  void HandleWindowCall(const flutter::MethodCall<flutter::EncodableValue>& call,
                        std::unique_ptr<flutter::MethodResult<flutter::EncodableValue>> result);
  void ApplyPanelStyle(bool topmost);
  void ApplyNormalStyle(bool taskbar);
  void SetRoundRegion(int w, int h, int radius);
  void ShowPanelAt(int x, int y, int w, int h, bool activate);

  flutter::DartProject project_;
  std::unique_ptr<flutter::FlutterViewController> flutter_controller_;
  std::unique_ptr<flutter::MethodChannel<flutter::EncodableValue>> window_channel_;
  bool panel_mode_ = false;
};

#endif  // RUNNER_FLUTTER_WINDOW_H_
