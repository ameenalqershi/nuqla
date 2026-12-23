import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/row_icons.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../audit_log_controller.dart';

/// Who changed what, on the original control 24 and 75.
final class AuditScreens extends ScreenFeature {
  AuditScreens(this.shell, this.audit, {this.words = const {}});

  final ScreenShell shell;
  final AuditLogController audit;

  /// The reasons and document names this deployment uses.
  final Map<String, String> words;

  static const _rows = {
    'control-24-fig-32:2870': 0,
    'control-24-fig-32:2872': 1,
    'control-24-fig-32:2874': 2,
    'control-24-fig-32:2876': 3,
  };

  @override
  Widget? value(String key, Text original) => key.startsWith('control-audit-') ? slotText(original, _text(key)) : null;

  @override
  IconData? rowIcon(String key) {
    if (!key.startsWith('control-audit-icon-')) return null;
    final index = rowOf(key);
    if (index >= audit.rows.length) return null;
    final event = audit.rows[index];
    return subjectIcons[auditSubject(event.action)];
  }

  String _text(String key) {
    final x = audit;
    if (key.startsWith('control-audit-detail-')) {
      final d = x.detail;
      if (d == null) return key.endsWith('action') && x.busy ? 'جارٍ التحميل' : '—';
      return switch (key) {
        'control-audit-detail-action' => auditTitle(d.event),
        'control-audit-detail-actor' => d.actorDisplayName,
        'control-audit-detail-before' => auditValue(d.event.action, d.previousValue, words),
        'control-audit-detail-after' => auditValue(d.event.action, d.newValue, words),
        _ => auditTime(d.event.occurredAt),
      };
    }
    final index = int.parse(key.split('-').last), rows = x.rows;
    if (index < rows.length) {
      final e = rows[index];
      return key.contains('-title-') ? auditTitle(e) : '${e.actorDisplayName} • ${auditTime(e.occurredAt)}';
    }
    if (index != 0 || !key.contains('-title-')) return '';
    return x.busy
        ? 'جارٍ التحميل'
        : !x.canList
        ? 'سجل التدقيق غير متاح'
        : x.error != null
        ? x.error!.startsWith('سجل التدقيق') ? 'سجل التدقيق خارج نطاقك' : 'تعذر تحميل السجل'
        : 'لا توجد أحداث';
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 75
      ? shown
      : [
          ...shown,
          const ScreenAction('control-75-value-before', 'القيمة السابقة كاملة', Rect.fromLTWH(20, 272, 350, 65), 75),
          const ScreenAction('control-75-value-after', 'القيمة الجديدة كاملة', Rect.fromLTWH(20, 348, 350, 65), 75),
        ];

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 24) unawaited(_read(context, audit.load));
    if (screen == 75) unawaited(_read(context, audit.open));
  }

  Future<void> _read(BuildContext c, Future<void> Function() read) async {
    await read();
    if (audit.error != null && shell.here(c)) shell.notice(c, audit.error!);
  }

  @override
  bool hasBelow(int screen) => screen == 24 && audit.hasNext;

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != 24) return false;
    if (velocity.abs() >= 100) await _read(c, velocity < 0 ? audit.next : audit.previous);
    return true;
  }

  @override
  Set<int>? get pressScreens => const {24, 26, 75};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if ((screen == 26 || screen == 75) && t == 24) return false;
    if (screen == 24 && t == 75) {
      final index = _rows[action.id] ?? -1;
      if (index == 0 && audit.rows.isEmpty) {
        if (!audit.canList) {
          shell.notice(c, 'سجل التدقيق خارج صلاحيات دورك');
        } else if (audit.busy) {
          shell.notice(c, 'جارٍ تحميل السجل');
        } else if (audit.error != null) {
          await _read(c, audit.load);
        } else {
          shell.notice(c, 'لا توجد أحداث في السجل');
        }
        return true;
      }
      if (index < 0 || index >= audit.rows.length) return true;
      if (!audit.canOpen) {
        shell.notice(c, 'تفاصيل الأحداث خارج صلاحيات دورك');
        return true;
      }
      audit.select(audit.rows[index]);
      return false;
    }
    if (screen != 75 || !action.id.startsWith('control-75-value')) return null;
    if (audit.detail case final d?) await _showValues(c, d);
    return true;
  }

  String _full(AuditDetail d, String? value) => value == null ? '—' : auditWords(d.event.action, value, words);

  Future<void> _showValues(BuildContext c, AuditDetail d) => showDialog<void>(
    context: c,
    builder: (dialog) => Directionality(
      textDirection: TextDirection.rtl,
      child: AlertDialog(
        scrollable: true,
        title: Text(auditTitle(d.event)),
        content: SelectableText('قبل:\n${_full(d, d.previousValue)}\n\nبعد:\n${_full(d, d.newValue)}'),
        actions: [TextButton(onPressed: () => Navigator.pop(dialog), child: const Text('إغلاق'))],
      ),
    ),
  );
}
