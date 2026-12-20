import 'package:flutter/material.dart';

/// Palette for the V panel.
class PC {
  static const Color bg = Color.fromARGB(255, 32, 32, 32);
  static const Color bg2 = Color.fromARGB(255, 40, 40, 40);
  static const Color card = Color.fromARGB(255, 45, 45, 45);
  static const Color border = Color.fromARGB(255, 70, 70, 70);
  static const Color text = Color.fromARGB(255, 240, 240, 240);
  static const Color muted = Color.fromARGB(255, 160, 160, 160);
  static const Color accent = Color.fromARGB(255, 0, 120, 215);
  static const Color accentLight = Color.fromARGB(255, 0, 102, 204);
  static const Color selectFill = Color.fromARGB(255, 0x87, 0xC6, 0xF6);
  static const Color selectText = Color.fromARGB(255, 24, 24, 24);
  static const Color grayText = Color.fromARGB(255, 128, 128, 128);
  static const Color cmdErr = Color.fromARGB(255, 255, 190, 120);
}

/// Palette for the AI window.
class AC {
  static const Color bg = Color.fromARGB(255, 30, 30, 33);
  static const Color card = Color.fromARGB(255, 42, 42, 47);
  static const Color cardHover = Color.fromARGB(255, 52, 52, 58);
  static const Color btn = Color.fromARGB(255, 52, 52, 58);
  static const Color border = Color.fromARGB(255, 72, 72, 80);
  static const Color inputBg = Color.fromARGB(255, 40, 40, 45);
  static const Color inputBorder = Color.fromARGB(255, 72, 72, 79);
  static const Color textMain = Color.fromARGB(255, 240, 240, 244);
  static const Color textMuted = Color.fromARGB(255, 158, 158, 168);
  static const Color accent = Color.fromARGB(255, 135, 198, 246);
  static const Color accentText = Color.fromARGB(255, 24, 24, 24);
  static const Color chatBg = Color.fromARGB(255, 38, 38, 42);
  static const Color error = Color.fromARGB(255, 240, 150, 150);
}

/// Palette for the settings window.
class SC {
  static const Color bg = Color.fromARGB(255, 28, 28, 31);
  static const Color title = Color.fromARGB(255, 255, 255, 255);
  static const Color text = Color.fromARGB(255, 232, 232, 236);
  static const Color muted = Color.fromARGB(255, 154, 154, 164);
  static const Color label = Color.fromARGB(255, 185, 185, 195);
  static const Color inputBg = Color.fromARGB(255, 40, 40, 45);
  static const Color inputBorder = Color.fromARGB(255, 80, 80, 90);
  static const Color btn = Color.fromARGB(255, 52, 52, 58);
  static const Color btnBorder = Color.fromARGB(255, 80, 80, 90);
  static const Color link = Color.fromARGB(255, 140, 194, 255);
  static const Color save = Color.fromARGB(255, 48, 126, 235);
  static const Color ok = Color.fromARGB(255, 76, 201, 132);
}

const String kFont = 'Microsoft YaHei UI';
const String kUiFont = 'Segoe UI';

TextStyle ts(double px, Color c, {FontWeight w = FontWeight.w400, String family = kFont}) =>
    TextStyle(
      fontSize: px,
      color: c,
      fontWeight: w,
      fontFamily: family,
      height: 1.2,
      decoration: TextDecoration.none,
    );
