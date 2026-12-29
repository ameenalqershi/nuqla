import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/row_icons.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../audit_log_controller.dart';
import 'audit_browser.dart';

/// Who changed what, on the original control 24 and 75.
final class AuditScreens extends ScreenFeature {
  AuditScreens(this.shell, this.audit, {this.words = const {}});

  final ScreenShell shell;
  final AuditLogController audit;

  /// The reasons and document names this deployment uses.
  final Map<String, String> words;

  /// The four drawn rows of 24.
  static const _rows = {
    'control-24-fig-32:2870',
    'control-24-fig-32:2872',
    'control-24-fig-32:2874',
    'control-24-fig-32:2876',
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
    // A role that may read the log sees all of it in the list above; the drawn rows stay blank beneath.
    final first = key.contains('-title-') && key.endsWith('-0');
    return first && !x.canList ? 'سجل التدقيق غير متاح' : '';
  }

  /// Staff who may read the log see all of it on 24, in place of the four drawn rows.
  @override
  List<Widget> extras(BuildContext context, int screen) => screen != 24 || !audit.canList
      ? const []
      : [
          Positioned(
            top: 110,
            left: 0,
            width: 390,
            height: 712,
            child: AuditBrowser(audit: audit, onOpen: _open),
          ),
        ];

  void _open(BuildContext c, AuditEvent event) {
    if (!shell.here(c)) return;
    if (!audit.canOpen) return shell.notice(c, 'تفاصيل الأحداث خارج صلاحيات دورك');
    audit.select(event);
    shell.go(c, 75);
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => switch (screen.number) {
    // The rows of the list answer for themselves.
    24 when audit.canList => [
      for (final a in shown)
        if (!_rows.contains(a.id)) a,
    ],
    75 => [
      ...shown,
      const ScreenAction('control-75-value-before', 'القيمة السابقة كاملة', Rect.fromLTWH(20, 272, 350, 65), 75),
      const ScreenAction('control-75-value-after', 'القيمة الجديدة كاملة', Rect.fromLTWH(20, 348, 350, 65), 75),
    ],
    _ => shown,
  };

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 24 ? audit.fresh() : null;

  @override
  void enter(BuildContext context, int screen) {
    // Each visit starts from the newest event, with nothing typed or chosen.
    if (screen == 24) unawaited(audit.load(const AuditQuery()));
    if (screen == 75) unawaited(_read(context, audit.open));
  }

  /// Back on the list: the events recorded meanwhile come in above the rows, which stay in place.
  @override
  void resume(BuildContext context, int screen) {
    if (screen == 24) unawaited(audit.fresh());
  }

  Future<void> _read(BuildContext c, Future<void> Function() read) async {
    await read();
    if (audit.error != null && shell.here(c)) shell.notice(c, audit.error!);
  }

  /// The list scrolls by itself, so no drag on 24 turns a page.
  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async => screen == 24;

  @override
  Set<int>? get pressScreens => const {24, 26, 75};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    // Back from one event to the list as it was left, at the same place and with the same search.
    if (screen == 75 && t == 24 && Navigator.of(c).canPop()) {
      shell.backTo(c, 24);
      return true;
    }
    if ((screen == 26 || screen == 75) && t == 24) return false;
    if (screen == 24 && t == 75) {
      // Only a role without the log keeps the drawn rows; the list answers its own rows.
      if (!audit.canList) shell.notice(c, 'سجل التدقيق خارج صلاحيات دورك');
      return true;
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
