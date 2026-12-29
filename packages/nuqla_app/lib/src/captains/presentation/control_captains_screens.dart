import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../fleet/application/fleet_summary_controller.dart';
import '../../shared/list_filter.dart';
import '../../shared/list_handoff.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../captain_account_controller.dart';
import '../captain_text.dart';
import '../control_captains_controller.dart';
import '../document_review_controller.dart';

/// Captains on the original control 6, 7, 67 and 68, and their documents on 8.
final class ControlCaptainsScreens extends ScreenFeature {
  ControlCaptainsScreens(
    this.shell,
    this.handoff, {
    required this.kinds,
    this.captains,
    this.account,
    this.review,
    this.fleet,
    this.showsStatement,
  });

  final ScreenShell shell;
  final ListHandoff handoff;

  /// The names of the document kinds.
  final Map<String, String> kinds;

  /// Null while captains are not managed here; then nothing is shown or opened.
  final ControlCaptainsController? captains;
  final CaptainAccountController? account;
  final DocumentReviewController? review;
  final FleetSummaryController? fleet;

  /// Whether this staff member may open the captain's statement.
  final bool Function()? showsStatement;
  bool _suspendedList = false;

  /// The original control 67 lists the suspended captains now.
  bool get showsSuspended => _suspendedList && captains?.filtered != true;

  static const _screens = [6, 7, 8, 67, 68];
  static const _rows = {
    'control-67-fig-32:2938': 0,
    'control-67-fig-32:2940': 1,
    'control-67-fig-32:2942': 2,
    'control-67-fig-32:2944': 3,
    'control-68-fig-32:2948': 0,
    'control-68-fig-32:2950': 1,
    'control-68-fig-32:2952': 2,
  };
  Captain? _rowAt(int index) {
    final rows = captains?.rows ?? const <Captain>[];
    return index >= 0 && index < rows.length ? rows[index] : null;
  }

  @override
  Widget? value(String key, Text original) => key.startsWith('control-captain') ? slotText(original, _text(key)) : null;

  String _text(String key) {
    final x = captains, c = x?.selected;
    if (key == 'control-captains-title')
      return x?.filtered == true
          ? x!.applied.summary(captainStates, 'كل الكباتن')
          : _suspendedList
          ? 'الحسابات الموقوفة'
          : 'الكباتن النشطون';
    if (key == 'control-captain-unavailable-1' && c != null && account?.mayChange('captain') == true)
      return c.status == 'suspended' ? 'إعادة تفعيل الحساب' : 'تعليق الحساب';
    final counts = key.startsWith('control-captains-menu-') ? fleet?.captains : null;
    if (counts != null) {
      final text = switch (key) {
        'control-captains-menu-active' => '${counts.availableCaptains} متاح الآن',
        'control-captains-menu-requests' => '${counts.pendingCaptains} بانتظار المراجعة',
        'control-captains-menu-unavailable-0' => '${counts.suspendedCaptains} موقوف',
        'control-captains-menu-unavailable-1' =>
          counts.averageRating == null ? 'لا توجد تقييمات' : 'متوسط ${counts.averageRating!.toStringAsFixed(2)}',
        _ => null,
      };
      if (text != null) return text;
    }
    if (key == 'control-captains-menu-unavailable-0' && account != null && x?.canList == true) return 'ضمن صلاحياتك';
    if (key == 'control-captains-menu-unavailable-2' && x?.canList == true) return 'بالمدينة والحالة والفئة والتوثيق';
    if (key.startsWith('control-captains-menu-')) {
      return key.contains('unavailable') || x?.canList != true ? 'غير متاح' : 'ضمن صلاحياتك';
    }
    if (key.startsWith('control-captain-row-')) {
      final index = int.tryParse(key.split('-').last) ?? -1, row = _rowAt(index);
      if (row == null) {
        if (index != 0 || !key.contains('-title-')) return '';
        return x?.busy == true
            ? 'جارٍ تحميل الكباتن'
            : x?.error != null
            ? 'تعذر تحميل الكباتن'
            : x?.canList != true
            ? 'قائمة الكباتن غير متاحة'
            : 'لا توجد نتائج';
      }
      if (key.contains('-mark-')) return '•';
      if (key.contains('-title-')) return captainName(row);
      return row.status == 'approved' && row.availability != 'offline'
          ? '${captainState(row)} • ${captainRating(row)}'
          : captainState(row);
    }
    if (key == 'control-captain-document-images') {
      final r = review, pending = (x?.documents ?? const <Document>[]).where((d) => d.status == 'pending');
      if (r == null) return 'عرض الملفات غير متاح بعد';
      if (r.busy) return 'جارٍ التنفيذ';
      if (!r.canOpen) return 'غير متاح';
      return pending.isEmpty
          ? x?.hasMoreDocuments == true
                ? 'اسحب لأعلى لبقية الوثائق'
                : 'لا توجد وثائق بانتظار القرار'
          : pending.every(r.opened)
          ? x!.hasMoreDocuments
                // Approval needs every file opened, and the list shows three at a time.
                ? 'اسحب لأعلى لبقية الوثائق'
                : 'فُتحت ملفات هذه الصفحة'
          : 'اضغط الوثيقة لعرض ملفها';
    }
    if (key.startsWith('control-captain-document-')) {
      final index = int.tryParse(key.split('-').last) ?? -1, rows = x?.documents ?? const <Document>[];
      final title = key.contains('-title-');
      if (index < 0 || index >= rows.length) {
        if (index != 0 || !title) return '';
        return x?.busy == true
            ? 'جارٍ تحميل الوثائق'
            : x?.error != null
            ? 'تعذر تحميل الوثائق'
            : c == null || x?.canReadDocuments != true
            ? 'الوثائق غير متاحة'
            : 'لا توجد وثائق مرفوعة';
      }
      return title ? kinds[rows[index].kind] ?? rows[index].kind : documentState(rows[index]);
    }
    if (key == 'control-captain-unavailable-0' && c != null && showsStatement?.call() == true) return 'كشف الحساب';
    if (key.startsWith('control-captain-unavailable-')) return 'غير متاح';
    if (c == null) return key == 'control-captain-name' ? 'الكابتن غير متاح' : '—';
    final v = c.vehicle;
    return switch (key) {
      'control-captain-name' => captainName(c),
      'control-captain-state' => captainState(c),
      'control-captain-vehicle' => v == null ? 'لا توجد مركبة مسجلة' : '${v.make} ${v.model}',
      'control-captain-plate' => v == null ? '—' : 'لوحة ${v.plate} • ${v.color}',
      'control-captain-rating' => captainRating(c),
      'control-captain-documents' => x?.canReadDocuments == true ? 'عرض حالة الوثائق' : 'غير متاح',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    if (screen.number != 67 && screen.number != 68) return shown;
    final x = captains, hidden = x == null || x.busy || screen.number == 68 && !x.canReadDocuments;
    return [
      for (final a in shown)
        if (_rows[a.id] case final index?) ...[
          if (!hidden)
            if (_rowAt(index) case final row?)
              ScreenAction(a.id, captainName(row), a.rect, a.target, visible: a.visible),
        ] else
          a,
    ];
  }

  @override
  Future<void>? refresh(BuildContext context, int screen) => switch (screen) {
    6 => fleet?.loadCaptains(),
    67 || 68 => captains?.refresh(),
    7 => captains?.again(),
    8 => captains?.atTopOfDocuments == true ? captains!.refreshDocuments() : null,
    _ => null,
  };

  @override
  void enter(BuildContext context, int screen) {
    final x = captains;
    if (x == null) return;
    switch (screen) {
      case 6:
        _suspendedList = false;
        unawaited(fleet?.loadCaptains());
      case 67:
        final filter = handoff.takeCaptains();
        unawaited(
          _read(context, () => filter != null ? x.filter(filter) : x.load(_suspendedList ? 'suspended' : 'approved')),
        );
      case 68:
        unawaited(_read(context, () => x.load('pending')));
      case 8:
        if (x.selected case final captain?) review?.begin(captain.id);
        unawaited(_read(context, x.loadDocuments));
    }
  }

  /// A captain decided or suspended on the screens above may have left this list.
  @override
  void resume(BuildContext context, int screen) {
    if (screen == 67 || screen == 68) unawaited(_refresh(context));
  }

  Future<void> _refresh(BuildContext c) async {
    final x = captains;
    if (x == null) return;
    // Someone who goes back quickly leaves the documents still loading.
    await shell.whenIdle(x, () => x.busy);
    if (c.mounted && shell.here(c)) await x.refresh();
  }

  Future<void> _read(BuildContext c, Future<void> Function() read) async {
    await read();
    final error = captains?.error;
    if (error != null && shell.here(c)) shell.notice(c, error);
  }

  @override
  bool hasBelow(int screen) => switch (screen) {
    8 => captains?.hasMoreDocuments == true,
    67 || 68 => captains?.hasNext == true,
    _ => false,
  };

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (!const [8, 67, 68].contains(screen)) return false;
    final x = captains;
    if (x != null && velocity.abs() >= 100 && shell.here(c)) {
      await _read(c, switch ((screen, velocity < 0)) {
        (8, true) => x.nextDocuments,
        (8, false) => x.previousDocuments,
        (_, true) => x.next,
        (_, false) => x.previous,
      });
    }
    return true;
  }

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) {
    final x = captains, account = this.account, t = action.target;
    if (x == null) return null;
    // The live map and the dashboard open the lists, not one captain.
    if (screen == 2 && t == 67 || screen == 1 && t == 8) {
      if (!x.canList) return shell.denied(c, 'قائمة الكباتن خارج صلاحياتك');
      _suspendedList = false;
      shell.go(c, t == 67 ? 67 : 68);
      return true;
    }
    if (!_screens.contains(screen)) return null;
    if (screen == 6 && (t == 67 || t == 39 && account != null && x.canList)) {
      _suspendedList = t == 39;
      shell.go(c, 67);
      return true;
    }
    if (screen == 6 && t == 39) return shell.denied(c, 'الحسابات الموقوفة خارج صلاحياتك');
    if (t == null || screen == 6 && t == 68) return false;
    final selected = x.selected;
    if (screen == 7 && selected != null) {
      if (t == 11) return _vehicle(c, selected);
      if (t == 8 && !x.canReadDocuments) return shell.denied(c, 'وثائق الكباتن خارج صلاحياتك');
      if (t == 39 && account?.mayChange('captain') != true) return shell.denied(c, 'إدارة حسابات الكباتن خارج صلاحياتك');
    }
    if (screen == 7 && t == 39 && selected != null && account?.mayChange('captain') == true) {
      if (!const {'approved', 'pending', 'suspended'}.contains(selected.status)) {
        shell.notice(c, 'حالة هذا الحساب لا تسمح بتغييرها الآن');
        return true;
      }
      account!.begin(selected);
      shell.field('control-account-notes').clear();
      return false;
    }
    if (_rows[action.id] case final index?) {
      final row = _rowAt(index);
      return row == null || action.label != captainName(row) || !x.select(row);
    }
    if (screen == 7 && t == 8 && selected != null && x.canReadDocuments) return false;
    if (screen != 8) return null;
    shell.notice(c, 'قرار الوثائق يتطلب عرض الملف، وهو غير متاح بعد');
    return true;
  }

  /// The vehicle row of the original 07 says all that is known about the captain's vehicle.
  bool _vehicle(BuildContext c, Captain captain) {
    final v = captain.vehicle;
    shell.notice(
      c,
      v == null
          ? 'لا توجد مركبة مسجلة لهذا الكابتن'
          : '${v.make} ${v.model} ${v.manufactureYear} • لوحة ${v.plate} • ${v.color} • ${v.seats} مقاعد',
    );
    return true;
  }
}
