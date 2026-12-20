import 'package:flutter/material.dart';

import 'ai_view.dart';
import 'controller.dart';
import 'panel_view.dart';
import 'settings_view.dart';

int? _parsePort(List<String> args) {
  for (var i = 0; i < args.length; i++) {
    final a = args[i];
    if (a == '--port' && i + 1 < args.length) {
      return int.tryParse(args[i + 1].trim());
    }
    if (a.startsWith('--port=')) {
      return int.tryParse(a.substring(7).trim());
    }
  }
  return null;
}

void main(List<String> args) {
  WidgetsFlutterBinding.ensureInitialized();
  final c = VModeController(port: _parsePort(args));
  c.host.start();
  runApp(VModeApp(controller: c));
}

class VModeApp extends StatelessWidget {
  const VModeApp({super.key, required this.controller});

  final VModeController controller;

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'Bing V Mode',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        brightness: Brightness.dark,
        scaffoldBackgroundColor: const Color.fromARGB(255, 32, 32, 32),
        fontFamily: 'Microsoft YaHei UI',
        splashFactory: NoSplash.splashFactory,
        highlightColor: Colors.transparent,
        hoverColor: Colors.transparent,
        textSelectionTheme: const TextSelectionThemeData(
          cursorColor: Color.fromARGB(255, 135, 198, 246),
          selectionColor: Color.fromARGB(90, 135, 198, 246),
          selectionHandleColor: Color.fromARGB(255, 135, 198, 246),
        ),
      ),
      home: Material(
        color: const Color(0xFF202020),
        child: _Root(controller: controller),
      ),
    );
  }
}

class _Root extends StatelessWidget {
  const _Root({required this.controller});

  final VModeController controller;

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: controller,
      builder: (context, _) {
        switch (controller.mode) {
          case AppMode.panel:
            return PanelView(c: controller);
          case AppMode.ai:
            return AiView(c: controller);
          case AppMode.settings:
            return SettingsView(c: controller);
          case AppMode.hidden:
            return const ColoredBox(color: Color(0xFF202020));
        }
      },
    );
  }
}
