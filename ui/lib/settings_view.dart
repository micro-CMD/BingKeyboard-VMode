import 'package:flutter/material.dart';

import 'colors.dart';
import 'controller.dart';
import 'host_client.dart';

class SettingsView extends StatelessWidget {
  const SettingsView({super.key, required this.c});

  final VModeController c;

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: c,
      builder: (context, _) => _build(context),
    );
  }

  Widget _build(BuildContext context) {
    return Container(
      color: SC.bg,
      child: Stack(
        children: [
          Positioned(
            left: 18,
            top: 8,
            child: GestureDetector(
              behavior: HitTestBehavior.opaque,
              onPanStart: (_) => WindowControl.drag(),
              child: SizedBox(
                width: 460,
                height: 40,
                child: Align(
                  alignment: Alignment.centerLeft,
                  child: Text(
                    'Bing Keyboard · V 模式扩展',
                    style: ts(20, SC.title, w: FontWeight.w700),
                  ),
                ),
              ),
            ),
          ),
          Positioned(
            right: 16,
            top: 16,
            width: 28,
            height: 28,
            child: _SmallButton(
              label: '×',
              fontSize: 16,
              onTap: c.closeNormalWindow,
            ),
          ),
          Positioned(
            left: 26,
            top: 56,
            width: 498,
            child: Text(
              '保留 Bing 输入法的界面与主体，在 Bing 中文模式下输入 v 呼出增强 V 面板。',
              style: ts(12, SC.muted),
            ),
          ),
          _CheckRow(
            top: 92,
            label: '启用 V 模式（接管 Bing 输入法中文模式下的 v 键）',
            value: c.setEnabled,
            onChanged: c.setEnabledChanged,
          ),
          _CheckRow(
            top: 124,
            label: '开机自动启动（当前用户登录后自动运行）',
            value: c.setAutoStart,
            onChanged: c.setAutoStartChanged,
          ),
          _CheckRow(
            top: 156,
            label: '计算结果显示人民币大写与中文读法',
            value: c.setShowRmb,
            onChanged: c.setShowRmbChanged,
          ),
          _CheckRow(
            top: 188,
            label: '显示完整算式、辅助换算与进制候选',
            value: c.setShowExpr,
            onChanged: c.setShowExprChanged,
          ),
          Positioned(
            left: 26,
            top: 232,
            width: 496,
            child: Text(
              '自定义汇率（每行一条，格式 USD=7.20，表示 1 美元 = 7.20 人民币；CNY 固定为 1）',
              style: ts(12, SC.label),
            ),
          ),
          Positioned(
            left: 26,
            top: 256,
            width: 496,
            height: 112,
            child: _BoxedEditor(
              controller: c.ratesCtrl,
              hint: 'USD=7.20\nEUR=7.80\nHKD=0.92\nJPY=0.048',
              height: 112,
            ),
          ),
          Positioned(
            left: 26,
            top: 384,
            width: 496,
            child: Text(
              '常用语（每行一条，在 V 面板按 3 打开）',
              style: ts(12, SC.label),
            ),
          ),
          Positioned(
            left: 26,
            top: 408,
            width: 496,
            height: 130,
            child: _BoxedEditor(
              controller: c.phrasesCtrl,
              hint: '例如：\n您好，请问有什么可以帮您？\n稍等，我马上处理。',
              height: 130,
            ),
          ),
          if (c.saveStatus.isNotEmpty)
            Positioned(
              left: 26,
              top: 544,
              width: 250,
              height: 22,
              child: Align(
                alignment: Alignment.centerLeft,
                child: Text(
                  c.saveStatus,
                  maxLines: 1,
                  softWrap: false,
                  overflow: TextOverflow.ellipsis,
                  style: ts(12, SC.ok),
                ),
              ),
            ),
          Positioned(
            left: 26,
            top: 568,
            width: 88,
            height: 36,
            child: _TextLink(label: '打开数据目录', onTap: c.openDataDir),
          ),
          Positioned(
            left: 130,
            top: 568,
            width: 80,
            height: 36,
            child: _TextLink(
              label: '退出扩展',
              color: SC.muted,
              hoverColor: SC.text,
              onTap: c.exitApp,
            ),
          ),
          Positioned(
            left: 280,
            top: 566,
            width: 82,
            height: 38,
            child: _SmallButton(
              label: '关闭',
              onTap: c.closeNormalWindow,
              height: 38,
              fontSize: 13,
            ),
          ),
          Positioned(
            left: 370,
            top: 566,
            width: 152,
            height: 38,
            child: _SmallButton(
              label: '保存并应用',
              onTap: c.saveSettings,
              height: 38,
              fontSize: 13,
              primary: true,
            ),
          ),
        ],
      ),
    );
  }
}

class _CheckRow extends StatelessWidget {
  const _CheckRow({
    required this.top,
    required this.label,
    required this.value,
    required this.onChanged,
  });

  final double top;
  final String label;
  final bool value;
  final ValueChanged<bool> onChanged;

  @override
  Widget build(BuildContext context) {
    return Positioned(
      left: 26,
      top: top,
      width: 496,
      height: 28,
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTap: () => onChanged(!value),
        child: Row(
          children: [
            Container(
              width: 20,
              height: 20,
              decoration: BoxDecoration(
                color: value ? SC.save : const Color.fromARGB(255, 40, 40, 45),
                borderRadius: BorderRadius.circular(4),
                border: Border.all(
                  color: value ? SC.save : const Color.fromARGB(255, 96, 96, 106),
                  width: 1,
                ),
              ),
              child: value
                  ? const Icon(Icons.check, size: 15, color: Colors.white)
                  : null,
            ),
            const SizedBox(width: 10),
            Expanded(
              child: Text(
                label,
                maxLines: 1,
                softWrap: false,
                overflow: TextOverflow.ellipsis,
                style: ts(12.5, SC.text),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _BoxedEditor extends StatelessWidget {
  const _BoxedEditor({
    required this.controller,
    required this.hint,
    required this.height,
  });

  final TextEditingController controller;
  final String hint;
  final double height;

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: SC.inputBg,
        borderRadius: BorderRadius.circular(6),
        border: Border.all(color: SC.inputBorder, width: 1),
      ),
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 5),
      child: TextField(
        controller: controller,
        maxLines: null,
        expands: true,
        textAlignVertical: TextAlignVertical.top,
        keyboardType: TextInputType.multiline,
        style: const TextStyle(
          fontFamily: 'Consolas',
          fontSize: 13.3,
          height: 1.35,
          color: SC.text,
          fontWeight: FontWeight.w400,
          decoration: TextDecoration.none,
        ),
        cursorColor: SC.save,
        decoration: InputDecoration(
          isCollapsed: true,
          border: InputBorder.none,
          hintText: hint,
          hintStyle: const TextStyle(
            fontFamily: 'Consolas',
            fontSize: 13.3,
            height: 1.35,
            color: Color.fromARGB(255, 108, 108, 120),
            decoration: TextDecoration.none,
          ),
        ),
      ),
    );
  }
}

class _SmallButton extends StatefulWidget {
  const _SmallButton({
    required this.label,
    required this.onTap,
    this.height = 28,
    this.fontSize = 12.5,
    this.primary = false,
  });

  final String label;
  final VoidCallback onTap;
  final double height;
  final double fontSize;
  final bool primary;

  @override
  State<_SmallButton> createState() => _SmallButtonState();
}

class _SmallButtonState extends State<_SmallButton> {
  bool _hover = false;

  @override
  Widget build(BuildContext context) {
    final Color bg;
    final Color fg;
    if (widget.primary) {
      bg = _hover ? const Color.fromARGB(255, 70, 144, 244) : SC.save;
      fg = Colors.white;
    } else {
      bg = _hover ? const Color.fromARGB(255, 68, 68, 78) : SC.btn;
      fg = SC.text;
    }
    return MouseRegion(
      cursor: widget.label == '×' ? SystemMouseCursors.basic : SystemMouseCursors.click,
      onEnter: (_) => setState(() => _hover = true),
      onExit: (_) => setState(() => _hover = false),
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTap: widget.onTap,
        child: Container(
          height: widget.height,
          alignment: Alignment.center,
          decoration: BoxDecoration(
            color: bg,
            borderRadius: BorderRadius.circular(7),
            border: Border.all(
              color: widget.primary ? bg : SC.btnBorder,
              width: 1,
            ),
          ),
          child: Text(
            widget.label,
            maxLines: 1,
            softWrap: false,
            overflow: TextOverflow.ellipsis,
            style: ts(widget.fontSize, fg, w: widget.primary ? FontWeight.w700 : FontWeight.w500),
          ),
        ),
      ),
    );
  }
}

class _TextLink extends StatefulWidget {
  const _TextLink({
    required this.label,
    required this.onTap,
    this.color = SC.link,
    this.hoverColor = Colors.white,
  });

  final String label;
  final VoidCallback onTap;
  final Color color;
  final Color hoverColor;

  @override
  State<_TextLink> createState() => _TextLinkState();
}

class _TextLinkState extends State<_TextLink> {
  bool _hover = false;

  @override
  Widget build(BuildContext context) {
    final c = _hover ? widget.hoverColor : widget.color;
    return MouseRegion(
      cursor: SystemMouseCursors.click,
      onEnter: (_) => setState(() => _hover = true),
      onExit: (_) => setState(() => _hover = false),
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTap: widget.onTap,
        child: Align(
          alignment: Alignment.centerLeft,
          child: Text(
            widget.label,
            maxLines: 1,
            softWrap: false,
            style: TextStyle(
              fontFamily: kFont,
              fontSize: 12,
              height: 1.2,
              color: c,
              decoration: TextDecoration.underline,
              decorationColor: c,
            ),
          ),
        ),
      ),
    );
  }
}
