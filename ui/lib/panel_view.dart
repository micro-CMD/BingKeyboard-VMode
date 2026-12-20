import 'dart:math' as math;

import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';

import 'colors.dart';
import 'controller.dart';

const List<String> kMenuTitles = [
  '计算',
  '剪贴板',
  '常用语',
  '语音输入',
  '表情符号',
  'AI助手',
  '隔空传送',
  '设置',
];

double _measureText(String s, TextStyle style) {
  if (s.isEmpty) return 0;
  final tp = TextPainter(
    text: TextSpan(text: s, style: style),
    textDirection: TextDirection.ltr,
    maxLines: 1,
  );
  tp.layout();
  final w = tp.width;
  tp.dispose();
  return w;
}

Widget _header(String title) {
  return Stack(
    children: [
      Positioned(
        left: 16,
        top: 18,
        width: 26,
        height: 26,
        child: Container(
          alignment: Alignment.center,
          decoration: BoxDecoration(
            color: PC.accent,
            borderRadius: BorderRadius.circular(7),
          ),
          child: Text(
            'V',
            style: ts(14.67, const Color(0xFFFFFFFF), w: FontWeight.w700, family: kUiFont),
          ),
        ),
      ),
      Positioned(
        left: 52,
        top: 16,
        width: 420,
        height: 32,
        child: Align(
          alignment: Alignment.centerLeft,
          child: Text(title, style: ts(16.67, PC.text, w: FontWeight.w700)),
        ),
      ),
    ],
  );
}

class PanelView extends StatelessWidget {
  const PanelView({super.key, required this.c});

  final VModeController c;

  @override
  Widget build(BuildContext context) {
    return Listener(
      onPointerSignal: (e) {
        if (e is PointerScrollEvent) c.onPanelWheel(e.scrollDelta.dy);
      },
      child: Container(
        decoration: BoxDecoration(
          color: PC.bg,
          borderRadius: BorderRadius.circular(12),
        ),
        foregroundDecoration: BoxDecoration(
          borderRadius: BorderRadius.circular(12),
          border: Border.all(color: PC.border, width: 1),
        ),
        clipBehavior: Clip.antiAlias,
        child: _buildPage(),
      ),
    );
  }

  Widget _buildPage() {
    switch (c.page) {
      case PanelPage.menu:
        return _buildMenu();
      case PanelPage.calc:
        return _CalcPage(c: c);
      case PanelPage.clipboard:
        return _buildListPage(
          title: '剪贴板',
          emptyText: '还没有剪贴板记录。复制任意文本后再打开这里。',
          count: c.clips.length,
          onTap: c.tapClipRow,
          itemBuilder: (i) => _ListRow(
            index: i,
            text: oneLine(c.clips[i], 160),
            trailing: '${c.clips[i].length} 字',
            selected: c.sel == i,
            width: c.panelW - 32,
          ),
        );
      case PanelPage.phrases:
        return _buildListPage(
          title: '常用语',
          emptyText: '还没有常用语。请到“设置”里添加（打开 V 菜单 → 8 设置）。',
          count: c.phrases.length,
          onTap: c.tapPhraseRow,
          itemBuilder: (i) => _ListRow(
            index: i,
            text: oneLine(c.phrases[i], 160),
            trailing: null,
            selected: c.sel == i,
            width: c.panelW - 32,
          ),
        );
      case PanelPage.transfer:
        return _buildTransfer();
      case PanelPage.hidden:
        return const SizedBox.expand();
    }
  }

  Widget _buildMenu() {
    const cardW = 160.0;
    const cardH = 46.0;
    const gapX = 8.0;
    const gapY = 8.0;
    const pad = 16.0;
    final children = <Widget>[];
    for (var i = 0; i < kMenuTitles.length; i++) {
      final row = i ~/ 2;
      final col = i % 2;
      final selected = c.menuIndex == i;
      children.add(Positioned(
        left: pad + col * (cardW + gapX),
        top: pad + row * (cardH + gapY),
        width: cardW,
        height: cardH,
        child: GestureDetector(
          behavior: HitTestBehavior.opaque,
          onTap: () => c.tapMenu(i),
          child: Container(
            decoration: BoxDecoration(
              color: selected ? PC.selectFill : PC.card,
              borderRadius: BorderRadius.circular(10),
              border: Border.all(color: selected ? PC.selectFill : PC.border, width: 1),
            ),
            child: Stack(
              children: [
                Positioned(
                  left: 8,
                  top: 12,
                  width: 22,
                  height: 22,
                  child: Container(
                    alignment: Alignment.center,
                    decoration: BoxDecoration(
                      color: selected
                          ? const Color.fromARGB(80, 255, 255, 255)
                          : const Color.fromARGB(255, 64, 64, 64),
                      borderRadius: BorderRadius.circular(5),
                    ),
                    child: Text(
                      '${i + 1}',
                      style: ts(
                        12,
                        selected ? PC.selectText : PC.grayText,
                        w: FontWeight.w700,
                        family: kUiFont,
                      ),
                    ),
                  ),
                ),
                Positioned(
                  left: 34,
                  top: 0,
                  right: 2,
                  bottom: 0,
                  child: Align(
                    alignment: Alignment.centerLeft,
                    child: Text(
                      kMenuTitles[i],
                      maxLines: 1,
                      softWrap: false,
                      overflow: TextOverflow.ellipsis,
                      style: ts(14, selected ? PC.selectText : PC.text, w: FontWeight.w700),
                    ),
                  ),
                ),
              ],
            ),
          ),
        ),
      ));
    }
    return Stack(clipBehavior: Clip.hardEdge, children: children);
  }

  Widget _buildListPage({
    required String title,
    required String emptyText,
    required int count,
    required void Function(int) onTap,
    required Widget Function(int index) itemBuilder,
  }) {
    final w = c.panelW.toDouble();
    final children = <Widget>[_header(title)];
    if (count == 0) {
      children.add(Positioned(
        left: 18,
        top: 74,
        width: w - 36,
        height: 50,
        child: Align(
          alignment: Alignment.centerLeft,
          child: Text(emptyText, style: ts(14, PC.muted)),
        ),
      ));
    } else {
      final visible = c.listVisibleCount(count);
      for (var vi = 0; vi < visible; vi++) {
        final idx = c.scroll + vi;
        if (idx >= count) break;
        children.add(Positioned(
          left: 16,
          top: 58 + vi * 42.0,
          width: w - 32,
          height: 40,
          child: GestureDetector(
            behavior: HitTestBehavior.opaque,
            onTap: () => onTap(idx),
            child: itemBuilder(idx),
          ),
        ));
      }
    }
    return Stack(clipBehavior: Clip.hardEdge, children: children);
  }

  Widget _buildTransfer() {
    final w = c.panelW.toDouble();
    final preview = c.transferText;
    return Stack(
      clipBehavior: Clip.hardEdge,
      children: [
        _header('隔空传送'),
        Positioned(
          left: 18,
          top: 60,
          width: w - 36,
          height: 24,
          child: Align(
            alignment: Alignment.centerLeft,
            child: Text('手机浏览器打开此地址', style: ts(12, PC.muted)),
          ),
        ),
        Positioned(
          left: 16,
          top: 84,
          width: w - 32,
          height: 48,
          child: Container(
            alignment: Alignment.centerLeft,
            padding: const EdgeInsets.symmetric(horizontal: 16),
            decoration: BoxDecoration(
              color: PC.bg2,
              borderRadius: BorderRadius.circular(10),
              border: Border.all(color: PC.accent, width: 1),
            ),
            child: Text(
              c.transferUrl,
              maxLines: 1,
              softWrap: false,
              overflow: TextOverflow.ellipsis,
              style: ts(18.67, PC.accentLight),
            ),
          ),
        ),
        Positioned(
          left: 18,
          top: 146,
          width: w - 36,
          height: 22,
          child: Align(
            alignment: Alignment.centerLeft,
            child: Text('当前剪贴板内容（手机打开后可见）：', style: ts(12, PC.muted)),
          ),
        ),
        Positioned(
          left: 16,
          top: 168,
          width: w - 32,
          height: 76,
          child: Container(
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            decoration: BoxDecoration(
              color: PC.card,
              borderRadius: BorderRadius.circular(10),
              border: Border.all(color: PC.border, width: 1),
            ),
            child: Text(
              preview.isEmpty ? '（剪贴板为空）' : preview,
              maxLines: 3,
              overflow: TextOverflow.ellipsis,
              style: ts(14, preview.isEmpty ? PC.muted : PC.text),
            ),
          ),
        ),
        // Clicking the URL region copies the address and closes the panel.
        Positioned(
          left: 0,
          top: 0,
          width: w,
          height: 146,
          child: GestureDetector(
            behavior: HitTestBehavior.opaque,
            onTap: () => c.copyTransferUrl(),
          ),
        ),
      ],
    );
  }
}

class _ListRow extends StatelessWidget {
  const _ListRow({
    required this.index,
    required this.text,
    required this.selected,
    required this.width,
    this.trailing,
  });

  final int index;
  final String text;
  final bool selected;
  final double width;
  final String? trailing;

  @override
  Widget build(BuildContext context) {
    final trailingW = trailing != null ? 86.0 : 12.0;
    return Container(
      decoration: selected
          ? BoxDecoration(color: PC.selectFill, borderRadius: BorderRadius.circular(8))
          : null,
      child: Stack(
        children: [
          Positioned(
            left: 8,
            top: 9,
            width: 22,
            height: 22,
            child: Container(
              alignment: Alignment.center,
              decoration: BoxDecoration(
                color: selected ? const Color.fromARGB(80, 255, 255, 255) : PC.card,
                borderRadius: BorderRadius.circular(6),
              ),
              child: Text(
                '${index + 1}',
                style: ts(
                  12,
                  selected ? PC.selectText : PC.muted,
                  w: FontWeight.w700,
                  family: kUiFont,
                ),
              ),
            ),
          ),
          Positioned(
            left: 40,
            top: 0,
            bottom: 0,
            width: math.max(10, width - 40 - trailingW),
            child: Align(
              alignment: Alignment.centerLeft,
              child: Text(
                text,
                maxLines: 1,
                softWrap: false,
                overflow: TextOverflow.ellipsis,
                style: ts(14, selected ? PC.selectText : PC.text),
              ),
            ),
          ),
          if (trailing != null)
            Positioned(
              right: 12,
              top: 0,
              bottom: 0,
              width: 78,
              child: Align(
                alignment: Alignment.centerRight,
                child: Text(
                  trailing!,
                  maxLines: 1,
                  softWrap: false,
                  overflow: TextOverflow.ellipsis,
                  style: ts(12, selected ? PC.selectText : PC.muted),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class _CalcPage extends StatelessWidget {
  const _CalcPage({required this.c});

  final VModeController c;

  static const double _pad = 16;
  static const double _boxTop = 58;
  static const double _boxH = 46;
  static const double _optTop = 112;
  static const double _listTop = 144;

  @override
  Widget build(BuildContext context) {
    final w = c.panelW.toDouble();
    final h = c.panelH.toDouble();
    final boxW = w - _pad * 2;
    final children = <Widget>[];

    children.add(_header('计算 / 换算'));

    // ----- input box -----
    final TextStyle bigStyle = ts(18.67, PC.text);
    Widget boxChild;
    if (c.expr.isEmpty) {
      boxChild = const Positioned(
        left: 14,
        right: 14,
        top: 0,
        bottom: 0,
        child: Align(
          alignment: Alignment.centerLeft,
          child: Text('输入算式 / 换算 / 日期', style: TextStyle(fontSize: 14, color: PC.muted, fontFamily: kFont, height: 1.2)),
        ),
      );
    } else {
      final avail = boxW - 28;
      var vis = c.expr;
      while (vis.length > 1 && _measureText(vis, bigStyle) > avail - 14) {
        vis = vis.substring(1);
      }
      if (vis.length < c.expr.length) vis = '…$vis';
      final vw = _measureText(vis, bigStyle);
      final caretLeft = math.min(boxW - 20, 14 + vw + 2);
      boxChild = Stack(
        clipBehavior: Clip.hardEdge,
        children: [
          Positioned(
            left: 14,
            top: 0,
            bottom: 0,
            width: avail,
            child: Align(
              alignment: Alignment.centerLeft,
              child: Text(vis, maxLines: 1, softWrap: false, style: bigStyle),
            ),
          ),
          Positioned(
            left: caretLeft,
            top: 12,
            width: 2,
            height: 22,
            child: const ColoredBox(color: PC.accentLight),
          ),
        ],
      );
    }
    children.add(Positioned(
      left: _pad,
      top: _boxTop,
      width: boxW,
      height: _boxH,
      child: Container(
        decoration: BoxDecoration(
          color: PC.bg2,
          borderRadius: BorderRadius.circular(10),
          border: Border.all(color: PC.border, width: 1),
        ),
        clipBehavior: Clip.antiAlias,
        child: Stack(children: [if (boxChild is Positioned) boxChild else Positioned.fill(child: boxChild)]),
      ),
    ));

    // ----- command options -----
    children.add(Positioned(
      left: _pad,
      top: _optTop,
      width: 110,
      height: 24,
      child: _CalcOption(
        text: 'PowerShell',
        selected: c.calcCmdMode == 1,
        onTap: () => c.toggleCmdMode(1),
      ),
    ));
    children.add(Positioned(
      left: _pad + 118,
      top: _optTop,
      width: 70,
      height: 24,
      child: _CalcOption(
        text: 'CMD',
        selected: c.calcCmdMode == 2,
        onTap: () => c.toggleCmdMode(2),
      ),
    ));

    // ----- list -----
    if (c.calc.isEmpty) {
      final examples = <List<String>>[
        ['12+3*4', '24'],
        ['100usd to cny', '720.00 CNY'],
        ['1m to cm', '100 cm'],
        ['sqrt(16) + 2^3', '12'],
        ['2026-12-31 - 2026-12-18', '13 天'],
        ['sin(30) + log(100)', '2.5'],
      ];
      for (var i = 0; i < examples.length; i++) {
        children.add(Positioned(
          left: _pad + 2,
          top: _listTop + 4 + i * 27.0,
          width: w - _pad * 2 - 2,
          height: 26,
          child: Row(
            children: [
              Text(examples[i][0], maxLines: 1, softWrap: false, style: ts(14, PC.text)),
              const SizedBox(width: 10),
              Flexible(
                child: Text(
                  '→  ${examples[i][1]}',
                  maxLines: 1,
                  softWrap: false,
                  overflow: TextOverflow.ellipsis,
                  style: ts(14, PC.accentLight),
                ),
              ),
            ],
          ),
        ));
      }
    } else {
      final rowH = c.calcCmdMode != 0 ? 22.0 : 42.0;
      final visible = c.calcVisibleCount();
      final rowW = w - _pad * 2;
      for (var vi = 0; vi < visible; vi++) {
        final idx = c.scroll + vi;
        if (idx >= c.calc.length) break;
        children.add(Positioned(
          left: _pad,
          top: _listTop + vi * rowH,
          width: rowW,
          height: rowH - 2,
          child: GestureDetector(
            behavior: HitTestBehavior.opaque,
            onTap: () => c.tapCalcRow(idx),
            child: _CalcRow(
              index: idx,
              cand: c.calc[idx],
              selected: idx == c.sel,
              compact: c.calcCmdMode != 0,
              width: rowW,
              height: rowH - 2,
            ),
          ),
        ));
      }
    }

    // ----- footer hint -----
    final String hint;
    if (c.calcCmdMode != 0) {
      hint = c.cmdRunning ? '命令执行中...' : '输入命令   Enter 执行   点击选项切换 PowerShell/CMD   Esc 返回';
    } else {
      hint = c.calc.isNotEmpty
          ? '↑↓ 选择   Enter 输入   选 PowerShell/CMD 可执行命令   Esc 返回'
          : '输入算式/命令   选 PowerShell/CMD 执行命令   Esc 返回菜单';
    }
    children.add(Positioned(
      left: _pad,
      top: h - _pad - 22,
      width: w - _pad * 2,
      height: 22,
      child: Align(
        alignment: Alignment.centerLeft,
        child: Text(
          hint,
          maxLines: 1,
          softWrap: false,
          overflow: TextOverflow.ellipsis,
          style: ts(12, PC.muted),
        ),
      ),
    ));

    return Stack(clipBehavior: Clip.hardEdge, children: children);
  }
}

class _CalcOption extends StatelessWidget {
  const _CalcOption({required this.text, required this.selected, required this.onTap});

  final String text;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      behavior: HitTestBehavior.opaque,
      onTap: onTap,
      child: Container(
        decoration: BoxDecoration(
          color: selected ? PC.selectFill : const Color.fromARGB(255, 52, 52, 56),
          borderRadius: BorderRadius.circular(6),
          border: Border.all(color: selected ? PC.selectFill : PC.border, width: 1),
        ),
        child: Stack(
          children: [
            Positioned(
              left: 8,
              top: 7,
              width: 10,
              height: 10,
              child: Container(
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  border: Border.all(
                    color: selected ? PC.selectText : PC.muted,
                    width: 1.2,
                  ),
                ),
                child: selected
                    ? Center(
                        child: Container(
                          width: 5,
                          height: 5,
                          decoration: const BoxDecoration(
                            shape: BoxShape.circle,
                            color: PC.selectText,
                          ),
                        ),
                      )
                    : null,
              ),
            ),
            Positioned(
              left: 24,
              top: 0,
              right: 2,
              bottom: 0,
              child: Align(
                alignment: Alignment.centerLeft,
                child: Text(
                  text,
                  maxLines: 1,
                  softWrap: false,
                  overflow: TextOverflow.ellipsis,
                  style: ts(12, selected ? PC.selectText : PC.text),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _CalcRow extends StatelessWidget {
  const _CalcRow({
    required this.index,
    required this.cand,
    required this.selected,
    required this.compact,
    required this.width,
    required this.height,
  });

  final int index;
  final Candidate cand;
  final bool selected;
  final bool compact;
  final double width;
  final double height;

  @override
  Widget build(BuildContext context) {
    if (compact) {
      final Color color;
      if (selected) {
        color = PC.selectText;
      } else if (cand.k == 'cmderr') {
        color = PC.cmdErr;
      } else if (cand.k == 'cmdsub') {
        color = PC.muted;
      } else {
        color = PC.text;
      }
      return Container(
        decoration: selected
            ? BoxDecoration(color: PC.selectFill, borderRadius: BorderRadius.circular(4))
            : null,
        padding: const EdgeInsets.only(left: 6, right: 6),
        alignment: Alignment.centerLeft,
        child: Text(
          cand.t,
          maxLines: 1,
          softWrap: false,
          overflow: TextOverflow.ellipsis,
          style: ts(12, color),
        ),
      );
    }

    final subStyle = ts(12, selected ? PC.selectText : PC.muted);
    var subW = 0.0;
    if (cand.s.isNotEmpty) {
      subW = _measureText(cand.s, subStyle) + 3;
      final cap = width / 2 - 10;
      if (subW > cap) subW = cap;
    }
    final rightReserve = subW > 0 ? subW + 14 : 0.0;
    final mainW = math.max(10.0, width - 48 - rightReserve);
    final isResult = cand.k == 'result' || cand.k == 'rmb' || cand.k == 'rmb2';
    final mainStyle = ts(
      14,
      selected ? PC.selectText : (cand.k == 'result' ? PC.accentLight : PC.text),
      w: isResult ? FontWeight.w700 : FontWeight.w400,
    );
    return Container(
      decoration: selected
          ? BoxDecoration(color: PC.selectFill, borderRadius: BorderRadius.circular(8))
          : null,
      child: Stack(
        children: [
          Positioned(
            left: 8,
            top: (height - 22) / 2,
            width: 22,
            height: 22,
            child: Container(
              alignment: Alignment.center,
              decoration: BoxDecoration(
                color: selected ? const Color.fromARGB(80, 255, 255, 255) : PC.card,
                borderRadius: BorderRadius.circular(6),
              ),
              child: Text(
                '${index + 1}',
                style: ts(
                  12,
                  selected ? PC.selectText : PC.muted,
                  w: FontWeight.w700,
                  family: kUiFont,
                ),
              ),
            ),
          ),
          Positioned(
            left: 40,
            top: 0,
            bottom: 0,
            width: mainW,
            child: Align(
              alignment: Alignment.centerLeft,
              child: Text(
                cand.t,
                maxLines: 1,
                softWrap: false,
                overflow: TextOverflow.ellipsis,
                style: mainStyle,
              ),
            ),
          ),
          if (subW > 0)
            Positioned(
              right: 12,
              top: 0,
              bottom: 0,
              width: subW,
              child: Align(
                alignment: Alignment.centerRight,
                child: Text(
                  cand.s,
                  maxLines: 1,
                  softWrap: false,
                  overflow: TextOverflow.ellipsis,
                  style: subStyle,
                ),
              ),
            ),
        ],
      ),
    );
  }
}
