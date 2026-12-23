import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../captain_text.dart';
import '../control_captains_controller.dart';
import '../document_review_controller.dart';
import 'document_viewer.dart';

/// Opening and deciding on a captain's documents on the original control 8 and 57.
final class DocumentReviewScreens extends ScreenFeature {
  DocumentReviewScreens(this.shell, this.captains, this.review, {required this.kinds});

  final ScreenShell shell;

  /// Null while documents are not reviewed here.
  final ControlCaptainsController? captains;
  final DocumentReviewController? review;
  final Map<String, String> kinds;

  static const _all = 'control-08-document-all';
  static const _reviewRowTops = [115.0, 191.0, 267.0];

  String _name(Document d) => kinds[d.kind] ?? d.kind;

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('control-document-')) return null;
    final r = review, d = r?.target;
    if (key == 'control-document-instructions')
      return shell.input(key, original, length: 500, hint: 'اختياري', enabled: d != null && r?.busy != true);
    if (key == 'control-document-reason')
      return PopupMenuButton<String>(
        key: const ValueKey('design-field-document-reason'),
        enabled: d != null && r?.busy != true,
        padding: EdgeInsets.zero,
        tooltip: 'سبب الرفض',
        onSelected: (value) {
          if (!shell.disposed) r?.chooseReason(value);
        },
        itemBuilder: (_) => [
          for (final e in (r?.reasons ?? const <String, String>{}).entries)
            PopupMenuItem<String>(value: e.key, child: Text(e.value)),
        ],
        child: slotText(original, r?.reasons[r.reasonCode] ?? 'اختر السبب'),
      );
    final captain = captains?.selected;
    return slotText(original, switch (key) {
      'control-document-captain' => captain == null ? 'الكابتن غير متاح' : captainName(captain),
      'control-document-kind' => d == null ? 'افتح ملف الوثيقة أولًا' : kinds[d.kind] ?? d.kind,
      'control-document-confirm' => r?.busy == true ? 'جارٍ التنفيذ' : 'تأكيد الرفض',
      _ => '—',
    });
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    final r = review;
    if (r == null || screen.number != 8) return shown;
    return [
      ...shown,
      for (final (i, d) in captains!.documents.take(_reviewRowTops.length).indexed)
        ScreenAction('control-08-document-$i', _name(d), Rect.fromLTWH(20, _reviewRowTops[i], 350, 65), 8),
      if (captains!.documents.isNotEmpty)
        const ScreenAction(_all, 'التحقق من الصور', Rect.fromLTWH(20, 343, 350, 65), 8),
    ];
  }

  @override
  void enter(BuildContext context, int screen) {
    if (captains != null && screen == 57) shell.field('control-document-instructions').clear();
  }

  /// A decision was just recorded on the screen above, so its document no longer waits.
  @override
  void resume(BuildContext context, int screen) {
    if (screen == 8) captains?.refreshDocuments().ignore();
  }

  @override
  Set<int>? get pressScreens => const {8, 57};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final r = review, t = action.target;
    if (r == null || screen != 8 && screen != 57 || t == null) return null;
    if (await shell.occupied(c, r, () => r.busy)) return true;
    if (screen == 57) {
      await _reject(c, r);
    } else if (t == 49) {
      await _approve(c, r);
    } else if (t == 57) {
      if (r.target != null) return false;
      final waiting = captains!.documents.any((d) => d.status == 'pending');
      if (!r.canDecide) return shell.denied(c, 'رفض الوثائق خارج صلاحياتك');
      shell.notice(
        c,
        waiting
            ? 'افتح ملف الوثيقة المراد رفضها أولًا'
            : 'لا توجد وثيقة بانتظار القرار',
      );
    } else if (action.id == _all) {
      await _openAll(c, r);
    } else {
      final rows = captains!.documents, index = int.tryParse(action.id.split('-').last) ?? -1;
      if (index >= 0 && index < rows.length && action.label == _name(rows[index])) {
        if (r.canOpen) {
          final all = await r.all() ?? rows;
          final first = all.indexWhere((d) => d.id == rows[index].id);
          if (shell.here(c)) await (first < 0 ? _open(c, r, rows, index) : _open(c, r, all, first));
        } else {
          shell.denied(c, 'عرض ملفات الوثائق خارج صلاحياتك');
        }
      }
    }
    return true;
  }

  Future<void> _open(BuildContext c, DocumentReviewController r, List<Document> rows, int first) => showDialog<void>(
    context: c,
    builder: (_) => Dialog.fullscreen(
      child: DocumentViewer(r, rows, first: first, captain: captains?.selected, kinds: kinds),
    ),
  );

  /// Every file of the captain in one viewer, from the first one that still waits.
  Future<void> _openAll(BuildContext c, DocumentReviewController r) async {
    if (!r.canOpen) {
      shell.denied(c, 'عرض ملفات الوثائق خارج صلاحياتك');
      return;
    }
    final rows = await r.all();
    if (!shell.here(c)) return;
    if (rows == null || rows.isEmpty) {
      shell.notice(c, r.error ?? 'لا توجد وثائق مرفوعة');
      return;
    }
    final waiting = rows.indexWhere((d) => d.status == 'pending' && !r.opened(d));
    await _open(c, r, rows, waiting < 0 ? 0 : waiting);
  }

  Future<void> _approve(BuildContext c, DocumentReviewController r) async {
    if (!r.canDecide) {
      shell.denied(c, 'اعتماد الوثائق خارج صلاحياتك');
      return;
    }
    final result = await r.approve();
    if (!shell.here(c)) return;
    if (result == ApprovalResult.captain) {
      shell.go(c, 49, replace: true);
      return;
    }
    await captains?.loadDocuments();
    if (shell.here(c))
      shell.notice(c, switch (result) {
        ApprovalResult.documentsOnly => 'اعتُمدت الوثائق، واعتماد الكابتن خارج صلاحياتك',
        ApprovalResult.already => 'الكابتن ووثائقه معتمدة من قبل، ولا شيء ينتظر الاعتماد',
        ApprovalResult.inactive => 'الوثائق معتمدة، والحساب موقوف فيُعاد تفعيله من «إدارة الحساب»',
        ApprovalResult.documentsOfInactive => 'اعتُمدت الوثائق، والحساب موقوف فيُعاد تفعيله من «إدارة الحساب»',
        _ => r.error ?? 'تعذر اعتماد الوثائق',
      });
  }

  Future<void> _reject(BuildContext c, DocumentReviewController r) async {
    if (!r.canReject) {
      shell.notice(c, r.target == null ? 'افتح ملف الوثيقة أولًا' : 'اختر سبب الرفض');
      return;
    }
    final done = await r.reject(shell.text('control-document-instructions'));
    if (!shell.here(c)) return;
    if (done) {
      shell.field('control-document-instructions').clear();
      shell.go(c, 49, replace: true);
    } else {
      shell.notice(c, r.error ?? 'تعذر رفض الوثيقة');
    }
  }
}
