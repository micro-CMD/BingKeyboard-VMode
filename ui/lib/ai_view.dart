import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import 'colors.dart';
import 'controller.dart';
import 'host_client.dart';

const String _kOpenRouterKeysUrl = 'https://openrouter.ai/settings/keys';
const String _kDoubaoBrowserUrl = 'https://www.doubao.com/chat/';

class AiView extends StatelessWidget {
  const AiView({super.key, required this.c});

  final VModeController c;

  @override
  Widget build(BuildContext context) {
    Widget body;
    switch (c.aiScreen) {
      case AiScreen.providers:
        body = _ProvidersScreen(c: c);
        break;
      case AiScreen.setup:
        body = _SetupScreen(c: c);
        break;
      case AiScreen.chat:
        body = _ChatScreen(c: c);
        break;
      case AiScreen.web:
        body = _WebScreen(c: c);
        break;
    }
    return ListenableBuilder(
      listenable: c,
      builder: (context, _) => Container(
        color: AC.bg,
        child: body,
      ),
    );
  }
}

// ---------------------------------------------------------------------------
// shared bits

class _HoverButton extends StatefulWidget {
  const _HoverButton({
    required this.label,
    required this.onTap,
    this.accent = false,
    this.height = 30,
    this.fontSize = 12,
    this.enabled = true,
    this.padding = const EdgeInsets.symmetric(horizontal: 8),
  });

  final String label;
  final VoidCallback? onTap;
  final bool accent;
  final double height;
  final double fontSize;
  final bool enabled;
  final EdgeInsets padding;

  @override
  State<_HoverButton> createState() => _HoverButtonState();
}

class _HoverButtonState extends State<_HoverButton> {
  bool _hover = false;

  @override
  Widget build(BuildContext context) {
    final Color bg;
    final Color fg;
    final Color border;
    if (widget.accent) {
      bg = widget.enabled
          ? (_hover ? const Color.fromARGB(255, 160, 214, 250) : AC.accent)
          : const Color.fromARGB(255, 80, 104, 122);
      fg = AC.accentText;
      border = bg;
    } else {
      bg = _hover && widget.enabled ? AC.cardHover : AC.btn;
      fg = widget.enabled ? AC.textMain : AC.textMuted;
      border = AC.border;
    }
    return MouseRegion(
      cursor: widget.enabled && widget.onTap != null
          ? SystemMouseCursors.click
          : SystemMouseCursors.basic,
      onEnter: (_) => setState(() => _hover = true),
      onExit: (_) => setState(() => _hover = false),
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTap: widget.enabled ? widget.onTap : null,
        child: Container(
          height: widget.height,
          padding: widget.padding,
          alignment: Alignment.center,
          decoration: BoxDecoration(
            color: bg,
            borderRadius: BorderRadius.circular(8),
            border: Border.all(color: border, width: 1),
          ),
          child: Text(
            widget.label,
            maxLines: 1,
            softWrap: false,
            overflow: TextOverflow.ellipsis,
            style: ts(widget.fontSize, fg, w: widget.accent ? FontWeight.w700 : FontWeight.w500),
          ),
        ),
      ),
    );
  }
}

class _DragArea extends StatelessWidget {
  const _DragArea({required this.child, this.width = 180, this.height = 34});

  final Widget child;
  final double width;
  final double height;

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      behavior: HitTestBehavior.opaque,
      onPanStart: (_) => WindowControl.drag(),
      child: SizedBox(width: width, height: height, child: child),
    );
  }
}

class _CloseButton extends StatelessWidget {
  const _CloseButton({required this.onTap, this.size = 28});

  final VoidCallback onTap;
  final double size;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: size,
      height: size,
      child: _HoverButton(
        label: '×',
        onTap: onTap,
        height: size,
        fontSize: 16,
        padding: EdgeInsets.zero,
      ),
    );
  }
}

class _AiInput extends StatelessWidget {
  const _AiInput({
    required this.controller,
    this.obscure = false,
    this.fontSize = 12.5,
    this.family = kFont,
    this.height = 26,
    this.hint,
  });

  final TextEditingController controller;
  final bool obscure;
  final double fontSize;
  final String family;
  final double height;
  final String? hint;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      height: height,
      child: TextField(
        controller: controller,
        obscureText: obscure,
        obscuringCharacter: '•',
        maxLines: 1,
        style: ts(fontSize, AC.textMain, family: family),
        cursorColor: AC.accent,
        decoration: InputDecoration(
          isDense: true,
          filled: true,
          fillColor: AC.inputBg,
          hintText: hint,
          hintStyle: ts(fontSize, AC.textMuted, family: family),
          contentPadding: EdgeInsets.symmetric(horizontal: 9, vertical: (height - fontSize * 1.5) / 2),
          enabledBorder: OutlineInputBorder(
            borderRadius: BorderRadius.circular(6),
            borderSide: const BorderSide(color: AC.inputBorder, width: 1),
          ),
          focusedBorder: OutlineInputBorder(
            borderRadius: BorderRadius.circular(6),
            borderSide: const BorderSide(color: AC.accent, width: 1),
          ),
        ),
      ),
    );
  }
}

class _LinkText extends StatefulWidget {
  const _LinkText({required this.text, required this.onTap, this.fontSize = 12});

  final String text;
  final VoidCallback onTap;
  final double fontSize;

  @override
  State<_LinkText> createState() => _LinkTextState();
}

class _LinkTextState extends State<_LinkText> {
  bool _hover = false;

  @override
  Widget build(BuildContext context) {
    return MouseRegion(
      cursor: SystemMouseCursors.click,
      onEnter: (_) => setState(() => _hover = true),
      onExit: (_) => setState(() => _hover = false),
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTap: widget.onTap,
        child: Text(
          widget.text,
          style: TextStyle(
            fontFamily: kFont,
            fontSize: widget.fontSize,
            height: 1.2,
            color: _hover ? const Color(0xFFFFFFFF) : AC.accent,
            decoration: TextDecoration.underline,
            decorationColor: _hover ? const Color(0xFFFFFFFF) : AC.accent,
          ),
        ),
      ),
    );
  }
}

// ---------------------------------------------------------------------------
// providers screen

class _ProviderCard extends StatefulWidget {
  const _ProviderCard({
    required this.title,
    required this.subtitle,
    required this.top,
    required this.onTap,
  });

  final String title;
  final String subtitle;
  final double top;
  final VoidCallback onTap;

  @override
  State<_ProviderCard> createState() => _ProviderCardState();
}

class _ProviderCardState extends State<_ProviderCard> {
  bool _hover = false;

  @override
  Widget build(BuildContext context) {
    return Positioned(
      left: 26,
      top: widget.top,
      width: 508,
      height: 88,
      child: MouseRegion(
        cursor: SystemMouseCursors.click,
        onEnter: (_) => setState(() => _hover = true),
        onExit: (_) => setState(() => _hover = false),
        child: GestureDetector(
          behavior: HitTestBehavior.opaque,
          onTap: widget.onTap,
          child: Container(
            padding: const EdgeInsets.symmetric(horizontal: 18),
            decoration: BoxDecoration(
              color: _hover ? AC.cardHover : AC.card,
              borderRadius: BorderRadius.circular(12),
              border: Border.all(color: _hover ? AC.accent : AC.border, width: 1),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                Text(widget.title, style: ts(15.5, AC.textMain, w: FontWeight.w700)),
                const SizedBox(height: 8),
                Text(
                  widget.subtitle,
                  maxLines: 1,
                  softWrap: false,
                  overflow: TextOverflow.ellipsis,
                  style: ts(12, AC.textMuted),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _ProvidersScreen extends StatelessWidget {
  const _ProvidersScreen({required this.c});

  final VModeController c;

  @override
  Widget build(BuildContext context) {
    return Stack(
      children: [
        Positioned(
          left: 20,
          top: 8,
          child: _DragArea(
            width: 300,
            height: 40,
            child: Align(
              alignment: Alignment.centerLeft,
              child: Text('AI 问答', style: ts(21.3, AC.textMain, w: FontWeight.w700)),
            ),
          ),
        ),
        Positioned(
          right: 18,
          top: 16,
          child: _CloseButton(onTap: c.closeNormalWindow),
        ),
        Positioned(
          left: 26,
          top: 56,
          width: 508,
          child: Text('选择一种回答方式。API Key 只保存在本机配置中。', style: ts(12, AC.textMuted)),
        ),
        _ProviderCard(
          title: 'OpenRouter',
          subtitle: '使用 openrouter.ai 的 API Key，可自定义模型',
          top: 92,
          onTap: () => c.aiChooseProvider('openrouter'),
        ),
        _ProviderCard(
          title: '自定义网址',
          subtitle: '任何兼容 OpenAI Chat Completions 的接口，网址与 Key 自己填',
          top: 196,
          onTap: () => c.aiChooseProvider('custom'),
        ),
        _ProviderCard(
          title: '豆包网页版',
          subtitle: '无需 Key，在窗口内直接打开豆包网页版',
          top: 300,
          onTap: c.aiOpenDoubao,
        ),
        Positioned(
          left: 26,
          top: 420,
          width: 508,
          child: Text(
            'OpenRouter 与自定义接口需要自己填写 API Key；豆包网页版不需要 Key。',
            style: ts(11.7, AC.textMuted),
          ),
        ),
      ],
    );
  }
}

// ---------------------------------------------------------------------------
// setup screen

class _SetupScreen extends StatelessWidget {
  const _SetupScreen({required this.c});

  final VModeController c;

  @override
  Widget build(BuildContext context) {
    final custom = c.aiProvider == 'custom';
    return Stack(
      children: [
        Positioned(
          left: 24,
          top: 14,
          child: _DragArea(
            width: 300,
            height: 34,
            child: Align(
              alignment: Alignment.centerLeft,
              child: Text(
                custom ? '自定义网址' : 'OpenRouter',
                style: ts(20, AC.textMain, w: FontWeight.w700),
              ),
            ),
          ),
        ),
        Positioned(right: 18, top: 16, child: _CloseButton(onTap: c.closeNormalWindow)),
        Positioned(
          left: 26,
          top: 54,
          width: 470,
          child: Text('填写后点击“开始对话”，设置会立即保存到本机。', style: ts(12, AC.textMuted)),
        ),
        if (custom) ...[
          Positioned(left: 26, top: 92, child: Text('接口地址', style: ts(12, AC.textMuted))),
          Positioned(
            left: 26,
            top: 114,
            width: 506,
            child: _AiInput(
              controller: c.setupUrlCtrl,
              family: kUiFont,
              hint: 'https://api.openai.com/v1',
            ),
          ),
          Positioned(left: 26, top: 152, child: Text('API Key', style: ts(12, AC.textMuted))),
          Positioned(
            left: 26,
            top: 174,
            width: 506,
            child: _AiInput(controller: c.setupKeyCtrl, obscure: true, family: kUiFont),
          ),
          Positioned(left: 26, top: 212, child: Text('模型', style: ts(12, AC.textMuted))),
          Positioned(
            left: 26,
            top: 234,
            width: 506,
            child: _AiInput(controller: c.setupModelCtrl, family: kUiFont, hint: 'gpt-4o-mini'),
          ),
        ] else ...[
          Positioned(left: 26, top: 92, child: Text('API Key', style: ts(12, AC.textMuted))),
          Positioned(
            left: 26,
            top: 114,
            width: 506,
            child: _AiInput(controller: c.setupKeyCtrl, obscure: true, family: kUiFont),
          ),
          Positioned(left: 26, top: 152, child: Text('模型', style: ts(12, AC.textMuted))),
          Positioned(
            left: 26,
            top: 174,
            width: 506,
            child: _AiInput(
              controller: c.setupModelCtrl,
              family: kUiFont,
              hint: 'openai/gpt-4o-mini',
            ),
          ),
          Positioned(
            left: 26,
            top: 214,
            child: _LinkText(
              text: '打开 OpenRouter 获取 API Key',
              onTap: () => c.aiOpenExternal(_kOpenRouterKeysUrl),
            ),
          ),
        ],
        if (c.aiSetupError.isNotEmpty)
          Positioned(
            left: 26,
            top: custom ? 286 : 470,
            width: 500,
            child: Text(c.aiSetupError, style: ts(12.5, AC.error, family: kFont)),
          ),
        Positioned(
          left: 290,
          top: 560,
          width: 104,
          height: 38,
          child: _HoverButton(
            label: '返回',
            onTap: c.aiShowProviders,
            height: 38,
            fontSize: 13,
          ),
        ),
        Positioned(
          left: 404,
          top: 560,
          width: 128,
          height: 38,
          child: _HoverButton(
            label: '开始对话',
            onTap: c.aiStartChat,
            accent: true,
            height: 38,
            fontSize: 13,
          ),
        ),
      ],
    );
  }
}

// ---------------------------------------------------------------------------
// chat screen

class _Avatar extends StatelessWidget {
  const _Avatar({required this.data});

  final String data;

  @override
  Widget build(BuildContext context) {
    try {
      final bytes = base64Decode(data);
      return ClipRRect(
        borderRadius: BorderRadius.circular(6),
        child: Image.memory(bytes, width: 24, height: 24, fit: BoxFit.cover, gaplessPlayback: true),
      );
    } catch (_) {
      return Container(
        width: 24,
        height: 24,
        decoration: BoxDecoration(
          color: AC.accent,
          borderRadius: BorderRadius.circular(6),
        ),
      );
    }
  }
}

class _ChatTranscript extends StatefulWidget {
  const _ChatTranscript({required this.c});

  final VModeController c;

  @override
  State<_ChatTranscript> createState() => _ChatTranscriptState();
}

class _ChatTranscriptState extends State<_ChatTranscript> {
  final ScrollController _scroll = ScrollController();

  @override
  void dispose() {
    _scroll.dispose();
    super.dispose();
  }

  void _stickToBottom() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      if (!_scroll.hasClients) return;
      final max = _scroll.position.maxScrollExtent;
      if (_scroll.offset != max) {
        _scroll.jumpTo(max);
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.c;
    _stickToBottom();
    final children = <Widget>[];
    for (final e in c.aiTranscript) {
      children.add(_entry(e));
    }
    if (c.aiBusy) {
      children.add(Padding(
        padding: const EdgeInsets.only(top: 10, left: 4, right: 4),
        child: Row(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            Text('正在思考…', style: ts(12, AC.textMuted)),
          ],
        ),
      ));
    }
    return Container(
      decoration: BoxDecoration(
        color: AC.chatBg,
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: AC.border, width: 1),
      ),
      clipBehavior: Clip.antiAlias,
      child: ListView(
        controller: _scroll,
        padding: const EdgeInsets.all(12),
        children: children,
      ),
    );
  }

  Widget _entry(ChatEntry e) {
    switch (e.kind) {
      case 'system':
        return Padding(
          padding: const EdgeInsets.symmetric(vertical: 6),
          child: Center(child: Text(e.text, style: ts(12, AC.textMuted))),
        );
      case 'user':
        return Padding(
          padding: const EdgeInsets.only(top: 8, bottom: 8, left: 70),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.end,
            children: [
              Padding(
                padding: const EdgeInsets.only(right: 4, bottom: 4),
                child: Text('你', style: ts(11, AC.textMuted)),
              ),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                decoration: BoxDecoration(
                  color: const Color.fromARGB(255, 52, 78, 102),
                  borderRadius: BorderRadius.circular(10),
                ),
                child: SelectableText(
                  e.text,
                  style: ts(13.3, AC.textMain).copyWith(height: 1.45),
                ),
              ),
            ],
          ),
        );
      case 'error':
        return Padding(
          padding: const EdgeInsets.only(top: 8, bottom: 8, right: 20),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Container(
                width: 24,
                height: 24,
                alignment: Alignment.center,
                decoration: BoxDecoration(
                  color: const Color.fromARGB(60, 240, 150, 150),
                  borderRadius: BorderRadius.circular(6),
                ),
                child: Text('!', style: ts(13, AC.error, w: FontWeight.w700, family: kUiFont)),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text('错误', style: ts(11, AC.error)),
                    const SizedBox(height: 4),
                    Container(
                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
                      decoration: BoxDecoration(
                        color: const Color.fromARGB(30, 240, 150, 150),
                        borderRadius: BorderRadius.circular(10),
                        border: Border.all(color: const Color.fromARGB(90, 240, 150, 150), width: 1),
                      ),
                      child: SelectableText(
                        e.text,
                        style: ts(13, AC.error).copyWith(height: 1.45),
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
        );
      default:
        return Padding(
          padding: const EdgeInsets.only(top: 8, bottom: 8, right: 20),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (e.avatar != null) _Avatar(data: e.avatar!),
              const SizedBox(width: 8),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(e.who, style: ts(11, AC.textMuted)),
                    const SizedBox(height: 4),
                    Container(
                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
                      decoration: BoxDecoration(
                        color: AC.card,
                        borderRadius: BorderRadius.circular(10),
                      ),
                      child: SelectableText(
                        e.text,
                        style: ts(13.3, AC.textMain).copyWith(height: 1.45),
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
        );
    }
  }
}

class _ChatScreen extends StatelessWidget {
  const _ChatScreen({required this.c});

  final VModeController c;

  @override
  Widget build(BuildContext context) {
    final Color statusColor =
        c.aiStatus.startsWith('请求失败') ? AC.error : AC.textMuted;
    return Stack(
      children: [
        Positioned(
          left: 20,
          top: 10,
          child: _DragArea(
            width: 190,
            height: 34,
            child: Align(
              alignment: Alignment.centerLeft,
              child: Text('AI 问答', style: ts(17.3, AC.textMain, w: FontWeight.w700)),
            ),
          ),
        ),
        Positioned(
          left: 218,
          top: 14,
          width: 80,
          height: 30,
          child: _HoverButton(label: '配置', onTap: c.aiShowSetup, height: 30),
        ),
        Positioned(
          left: 304,
          top: 14,
          width: 80,
          height: 30,
          child: _HoverButton(label: '切换', onTap: c.aiShowProviders, height: 30),
        ),
        Positioned(
          left: 390,
          top: 14,
          width: 86,
          height: 30,
          child: _HoverButton(label: '新对话', onTap: c.aiNewChat, height: 30),
        ),
        Positioned(
          right: 16,
          top: 15,
          child: _CloseButton(onTap: c.closeNormalWindow),
        ),
        Positioned(
          left: 24,
          top: 58,
          width: 512,
          height: 430,
          child: _ChatTranscript(c: c),
        ),
        Positioned(
          left: 24,
          top: 500,
          width: 424,
          height: 60,
          child: Container(
            decoration: BoxDecoration(
              color: AC.inputBg,
              borderRadius: BorderRadius.circular(10),
              border: Border.all(color: AC.inputBorder, width: 1),
            ),
            padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
            child: Focus(
              onKeyEvent: (node, event) {
                if (event is KeyDownEvent &&
                    (event.logicalKey == LogicalKeyboardKey.enter ||
                        event.logicalKey == LogicalKeyboardKey.numpadEnter) &&
                    !HardwareKeyboard.instance.isShiftPressed) {
                  c.aiSendQuestion();
                  return KeyEventResult.handled;
                }
                return KeyEventResult.ignored;
              },
              child: TextField(
                controller: c.askCtrl,
                focusNode: c.askFocus,
                enabled: !c.aiBusy,
                maxLines: null,
                expands: true,
                textAlignVertical: TextAlignVertical.top,
                keyboardType: TextInputType.multiline,
                textInputAction: TextInputAction.newline,
                style: ts(13.3, AC.textMain).copyWith(height: 1.4),
                cursorColor: AC.accent,
                decoration: InputDecoration(
                  isCollapsed: true,
                  border: InputBorder.none,
                  hintText: '输入问题，Enter 发送，Shift+Enter 换行',
                  hintStyle: ts(12.5, AC.textMuted),
                ),
              ),
            ),
          ),
        ),
        Positioned(
          left: 456,
          top: 500,
          width: 80,
          height: 60,
          child: _HoverButton(
            label: '发送',
            onTap: c.aiBusy ? null : c.aiSendQuestion,
            accent: true,
            enabled: !c.aiBusy,
            height: 60,
            fontSize: 14,
          ),
        ),
        Positioned(
          left: 24,
          top: 570,
          width: 512,
          height: 20,
          child: Text(
            c.aiStatus,
            maxLines: 1,
            softWrap: false,
            overflow: TextOverflow.ellipsis,
            style: ts(11.7, statusColor),
          ),
        ),
      ],
    );
  }
}

// ---------------------------------------------------------------------------
// Doubao web screen

class _WebPane extends StatefulWidget {
  const _WebPane({required this.c});

  final VModeController c;

  @override
  State<_WebPane> createState() => _WebPaneState();
}

class _WebPaneState extends State<_WebPane> {
  final GlobalKey _key = GlobalKey();
  bool _syncScheduled = false;

  void _scheduleSync() {
    if (_syncScheduled) return;
    _syncScheduled = true;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      _syncScheduled = false;
      if (!mounted) return;
      final ctx = _key.currentContext;
      if (ctx == null) return;
      final box = ctx.findRenderObject();
      if (box is! RenderBox || !box.hasSize) return;
      final origin = box.localToGlobal(Offset.zero);
      final dpr = View.of(ctx).devicePixelRatio;
      widget.c.syncWebViewBounds(
        Rect.fromLTWH(origin.dx, origin.dy, box.size.width, box.size.height),
        dpr,
      );
    });
  }

  @override
  Widget build(BuildContext context) {
    _scheduleSync();
    return SizedBox(key: _key, width: 560, height: 584);
  }
}

class _WebScreen extends StatelessWidget {
  const _WebScreen({required this.c});

  final VModeController c;

  @override
  Widget build(BuildContext context) {
    return Stack(
      children: [
        Positioned(
          left: 20,
          top: 8,
          child: _DragArea(
            width: 240,
            height: 38,
            child: Align(
              alignment: Alignment.centerLeft,
              child: Text('豆包网页版', style: ts(17.3, AC.textMain, w: FontWeight.w700)),
            ),
          ),
        ),
        Positioned(
          left: 276,
          top: 12,
          width: 78,
          height: 30,
          child: _HoverButton(label: '刷新', onTap: c.aiReloadDoubao, height: 30),
        ),
        Positioned(
          left: 360,
          top: 12,
          width: 78,
          height: 30,
          child: _HoverButton(
            label: '返回',
            onTap: () {
              c.hideWebView();
              c.aiWebBack();
            },
            height: 30,
          ),
        ),
        Positioned(
          left: 444,
          top: 12,
          width: 78,
          height: 30,
          child: _HoverButton(
            label: '关闭',
            onTap: () {
              c.hideWebView();
              c.closeNormalWindow();
            },
            height: 30,
          ),
        ),
        Positioned(
          left: 0,
          top: 56,
          width: 560,
          height: 584,
          child: const ColoredBox(color: Color.fromARGB(255, 38, 38, 42)),
        ),
        // Transparent native WebView2 host area.
        Positioned(
          left: 0,
          top: 56,
          width: 560,
          height: 584,
          child: _WebPane(c: c),
        ),
        if (c.aiWebError.isEmpty && c.aiWebLoading)
          Positioned(
            left: 0,
            top: 56,
            width: 560,
            height: 584,
            child: IgnorePointer(
              child: Container(
                color: const Color.fromARGB(255, 38, 38, 42),
                alignment: Alignment.center,
                child: Text('正在加载豆包网页版…', style: ts(14, AC.textMuted)),
              ),
            ),
          ),
        if (c.aiWebError.isNotEmpty)
          Positioned(
            left: 0,
            top: 56,
            width: 560,
            height: 584,
            child: Container(
              color: const Color.fromARGB(255, 38, 38, 42),
              child: Stack(
                children: [
                  Positioned(
                    left: 40,
                    top: 164,
                    width: 480,
                    height: 150,
                    child: Align(
                      alignment: Alignment.center,
                      child: Text(
                        '${c.aiWebError}\n可点击下方链接改用默认浏览器打开。',
                        textAlign: TextAlign.center,
                        style: ts(13.3, AC.error).copyWith(height: 1.5),
                      ),
                    ),
                  ),
                  Positioned(
                    left: 0,
                    right: 0,
                    top: 328,
                    child: Center(
                      child: _LinkText(
                        text: '用默认浏览器打开豆包',
                        fontSize: 13.3,
                        onTap: () => c.aiOpenExternal(_kDoubaoBrowserUrl),
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ),
      ],
    );
  }
}
