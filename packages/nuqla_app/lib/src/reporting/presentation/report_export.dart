import 'dart:async';
import 'dart:typed_data';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../data/report_artifact_transport.dart';
import '../report_text.dart';
import 'report_selection.dart';
import 'report_viewer.dart';

typedef ReportFileSaver = Future<bool> Function(String name, String contentType, Uint8List bytes);

/// Making a file of a report: chosen on the original control 22, asked for on
/// 36, and finished on 52 or 53.
final class ReportExport extends ScreenFeature {
  ReportExport(this.shell, this.selection, {required this.interval, this.save, this.pdfPages});

  final ScreenShell shell;
  final ReportSelection selection;

  /// The pause between two questions about a file that is being made.
  final Duration interval;

  /// Null where files cannot be opened.
  final ReportFileSaver? save;

  /// Null where PDF pages cannot be drawn; the phone then opens the file itself.
  final PdfPages? pdfPages;
  bool running = false;

  /// 52 returned to 36 to ask for the same file at once.
  bool _again = false;

  bool get allowed => permitted && save != null && selection.reporting.artifactTransport != null;

  bool get permitted => selection.may('createExport') && selection.may('getExport');

  /// Why export cannot start: the staff member's access, or this device and connection.
  String get refusal => permitted ? 'تصدير التقارير غير متاح على هذا الجهاز أو الاتصال' : 'لا تملك صلاحية تصدير التقارير';

  @override
  void enter(BuildContext context, int screen) {
    if (screen != 36 || !_again) return;
    _again = false;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (context.mounted && shell.here(context)) unawaited(create(context));
    });
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    switch ((screen, action.target)) {
      case (22, 36):
        await _choose(c);
      case (52, 36):
        _again = action.id == 'control-52-fig-32:2902';
        shell.go(c, 36, replace: true);
      case (53, 22) when action.id == 'control-53-fig-32:2906':
        await _open(c);
      case (53, 22):
        shell.backTo(c, 22);
      default:
        return null;
    }
    return true;
  }

  Future<void> _choose(BuildContext c) async {
    if (!allowed) return shell.notice(c, refusal);
    final kind = await chooseFrom(c, 'أي تقرير تريد تصديره؟', [for (final e in reportNames.entries) (e.key, e.value)]);
    if (kind == null || !shell.here(c)) return;
    selection
      ..openReport = null
      ..exportKind = kind
      ..format = 'csv';
    shell.go(c, 36);
  }

  /// Asks the server for the file and waits for it, as long as 36 stays open.
  Future<void> create(BuildContext c) async {
    final kind = selection.exportKind, reporting = selection.reporting;
    if (kind == null || running) return;
    final wanted = (kind, selection.days, selection.city?.id, selection.format!);
    final session = shell.auth.session;
    bool pending() => const {'queued', 'running'}.contains(reporting.exportStatus);
    running = true;
    shell.changed();
    try {
      if (selection.exportedAs == wanted && reporting.canRetryExport) {
        await reporting.retryExport();
      } else if (selection.exportedAs != wanted || !pending()) {
        reporting.selectForExport(selection.request(kind));
        selection.exportedAs = wanted;
        await reporting.createExport(selection.format!);
      }
      for (var i = 0; i < 30 && reporting.exportError == null && pending(); i++) {
        await Future<void>.delayed(interval);
        if (!shell.here(c) || !identical(session, shell.auth.session)) return;
        await reporting.refreshExport();
      }
    } finally {
      running = false;
      shell.changed();
    }
    if (!shell.here(c)) return;
    if (reporting.exportReady) {
      shell.go(c, 53, replace: true);
    } else if (reporting.exportStatus == 'failed') {
      shell.go(c, 52, replace: true);
    } else {
      final waiting = reporting.exportStatus == null
          ? 'تعذر إنشاء الملف. أعد المحاولة.'
          : 'ما زال الملف قيد الإنشاء. اضغط الزر للمتابعة.';
      shell.notice(c, reporting.exportError ?? waiting);
    }
  }

  Future<void> _open(BuildContext c) async {
    final reporting = selection.reporting, file = await reporting.downloadExport();
    if (!shell.here(c)) return;
    if (file == null) return shell.notice(c, reporting.exportError ?? 'انتهت صلاحية الملف. صدّر التقرير من جديد.');
    final pdf = file.contentType == 'application/pdf';
    if (pdf && pdfPages == null) return _share(c, file);
    await Navigator.of(c).push(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (page) => ReportViewer(
          title: reportNames[selection.exportKind] ?? 'التقرير',
          scope: '${reportPeriods[selection.days] ?? 'آخر ${selection.days} يومًا'} • ${selection.city?.name ?? 'كل المدن'}',
          bytes: file.bytes,
          pages: pdf ? pdfPages : null,
          share: () => _share(page, file),
        ),
      ),
    );
  }

  Future<void> _share(BuildContext c, ReportDownloadPayload file) async {
    final saved = await save!(
      'nuqla-${selection.exportKind ?? 'report'}-${file.fileName}',
      file.contentType,
      file.bytes,
    );
    if (!saved && c.mounted) shell.notice(c, 'تعذر فتح الملف على هذا الجهاز');
  }
}
