import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../documents/document_picker.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../captain_documents_controller.dart';
import '../captain_text.dart';

/// The captain's own documents on the original captain 16, 34, 36 and 37.
final class OwnDocumentScreens extends ScreenFeature {
  OwnDocumentScreens(this.shell, this.documents, this.picker, {required this.refusals, required this.joining});

  final ScreenShell shell;
  final CaptainDocumentsController documents;
  final DocumentPicker picker;

  /// What each reason of a refusal means.
  final Map<String, String> refusals;
  int _offset = 0;

  /// True until the captain is approved; a later renewal is not a registration.
  final bool Function() joining;

  static const _rows = {
    'captain-16-fig-19:2176': 0,
    'captain-16-fig-19:2178': 1,
    'captain-16-fig-19:2180': 2,
    'captain-16-fig-19:2182': 3,
  };

  String? _kindAt(int index) => index < 0 ? null : documents.kinds.keys.elementAtOrNull(_offset + index);

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('captain-document-')) return null;
    final x = documents;
    if (key.startsWith('captain-document-title-') || key.startsWith('captain-document-state-')) {
      final kind = _kindAt(int.parse(key.split('-').last));
      if (kind == null) return slotText(original, '');
      if (key.contains('-title-')) return slotText(original, x.kinds[kind]!);
      final document = x.documentFor(kind);
      return slotText(
        original,
        document != null
            ? documentState(document)
            : x.loaded
            ? 'لم تُرفع بعد'
            : x.busy
            ? 'جارٍ التحميل'
            : 'تعذر التحميل',
      );
    }
    if (key == 'captain-document-refusal' || key == 'captain-document-pending') {
      final d = x.current, reason = d?.rejectionReason;
      final text = key == 'captain-document-pending'
          ? original.data!
          : d == null
          ? 'الوثيقة غير متاحة'
          : [refusals[reason] ?? 'لم تُقبل الوثيقة', ?d.reuploadInstructions].join('. ');
      return Tooltip(
        message: text,
        child: Text(
          text,
          style: original.style,
          textDirection: original.textDirection,
          textAlign: original.textAlign,
          textHeightBehavior: original.textHeightBehavior,
          maxLines: 2,
          overflow: TextOverflow.ellipsis,
        ),
      );
    }
    final e = x.expiry;
    return slotText(original, switch (key) {
      'captain-document-kind' => x.kinds[x.kind] ?? 'اختر الوثيقة من القائمة',
      'captain-document-expiry' => e == null ? 'اختر التاريخ' : dateText(e),
      'captain-document-image' => x.hasImage ? 'تم اختيار الصورة' : 'إرفاق ملف واضح',
      'captain-document-submit' => x.busy ? 'جارٍ الرفع والفحص' : 'إرسال للمراجعة',
      _ => '—',
    });
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => switch (screen.number) {
    16 => [
      for (final a in shown)
        if (a.target == null)
          a
        else if (_kindAt(_rows[a.id] ?? -1) case final kind?)
          ScreenAction(a.id, documents.kinds[kind]!, a.rect, a.target, visible: a.visible),
    ],
    34 => [
      ...shown,
      const ScreenAction('captain-34-expiry', 'تاريخ الانتهاء', Rect.fromLTWH(20, 218, 350, 75), 34),
      const ScreenAction('captain-34-image', 'الصورة', Rect.fromLTWH(20, 310, 350, 75), 34),
    ],
    _ => shown,
  };

  @override
  Future<void>? refresh(BuildContext context, int screen) {
    if (screen == 36) return _decided(context);
    return screen == 16 || screen == 37 ? documents.load() : null;
  }

  /// The paper that waits on the original 36 may have been judged meanwhile.
  Future<void> _decided(BuildContext c) async {
    final waited = documents.current?.status == 'pending';
    await documents.load();
    if (!waited || !c.mounted || !shell.here(c)) return;
    if (documents.current?.status == 'rejected') shell.go(c, 37, replace: true);
    if (documents.current?.status == 'approved') {
      shell.notice(c, 'اعتُمدت الوثيقة: ${documents.kinds[documents.kind] ?? ''}');
      shell.backTo(c, 16);
    }
  }

  @override
  void enter(BuildContext context, int screen) {
    if (screen != 16) return;
    _offset = 0;
    unawaited(_load(context));
  }

  Future<void> _load(BuildContext c) async {
    await documents.load();
    if (documents.error != null && shell.here(c)) shell.notice(c, documents.error!);
  }

  @override
  bool hasBelow(int screen) => screen == 16 && _offset + 4 < documents.kinds.length;

  @override
  bool swipe(BuildContext c, int screen, double velocity) {
    if (screen != 16) return false;
    if (velocity <= -100 && _offset + 4 < documents.kinds.length) _offset += 4;
    if (velocity >= 100) _offset = (_offset - 4).clamp(0, documents.kinds.length);
    shell.redraw();
    return true;
  }

  @override
  Set<int>? get pressScreens => const {15, 16, 34, 36, 37};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final x = documents, t = action.target;
    if (screen == 15 && t == 16) return false;
    if (!const [16, 34, 36, 37].contains(screen)) return null;
    if (t == null) return false;
    switch ((screen, t)) {
      case (16, _):
        final kind = _kindAt(_rows[action.id] ?? -1);
        if (kind == null || x.busy || !x.loaded) return true;
        x.choose(kind);
        shell.go(c, switch (x.current?.status) {
          'pending' => 36,
          'rejected' => 37,
          _ => 34,
        });
      case (36, 16):
        shell.backTo(c, 16);
      case (37, 34):
        return x.kind == null;
      case (34, _):
        if (x.canEdit) await _edit(c, action.id);
      default:
        shell.notice(c, 'هذه العملية غير متاحة بعد');
    }
    return true;
  }

  Future<void> _edit(BuildContext c, String id) async {
    final x = documents;
    if (id == 'captain-34-expiry') {
      final date = await picker.expiry(c, 'تاريخ انتهاء الوثيقة');
      if (date != null && !shell.disposed && shell.here(c)) x.setExpiry(date);
    } else if (id == 'captain-34-image') {
      if (await picker.image(c) case final image?) x.setImage(image);
    } else if (!x.canSubmit) {
      // Name only what is still missing.
      shell.notice(c, x.expiry == null && !x.hasImage ? 'اختر تاريخ الانتهاء وأرفق صورة الوثيقة'
          : x.expiry == null ? 'اختر تاريخ انتهاء الوثيقة' : x.hasImage ? 'انتظر حتى ينتهي الإرسال الجاري' : 'أرفق صورة الوثيقة');
    } else {
      final done = await x.submit();
      if (!shell.here(c)) return;
      shell.notice(c, done ? 'أُرسلت الوثيقة للمراجعة' : x.error ?? 'تعذر إرسال الوثيقة');
      if (!done) return;
      shell.backTo(c, 16);
      // The last paper is in: the original 36 says that the review has begun.
      if (joining() && x.allSent) shell.navigator?.pushNamed('/screen/36');
    }
  }
}
