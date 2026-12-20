import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shell/screen_shell.dart';
import '../application/reporting_controller.dart';

/// What staff chose for the reports. The original 36 is the one filter screen
/// of every report, so the choices outlive the screen they were made on.
final class ReportSelection {
  ReportSelection(this.shell, this.reporting) {
    var known = _current;
    shell.onSessionChange(() {
      if (shell.disposed || identical(known, _current)) return;
      known = _current;
      reporting.bindSession(known);
      _clear();
    });
  }

  final ScreenShell shell;
  final ReportingController reporting;
  int days = 30;
  City? city;

  /// The report screen that 36 was opened from; null when a file was asked for.
  int? openReport;

  /// The report chosen for a file.
  String? exportKind;

  /// 'csv' or 'pdf'; null shows the report on the screen.
  String? format;

  /// The choices the current file was asked for with.
  (String, int, String?, String)? exportedAs;

  Session? get _current => shell.auth.busy ? null : shell.auth.session;

  /// Ends access to every report at once, before the server confirms signing out.
  void close() => reporting.bindSession(null);

  void _clear() {
    days = 30;
    city = null;
    openReport = null;
    exportKind = null;
    exportedAs = null;
    format = null;
  }

  bool may(String operation) {
    final session = _current;
    return session?.role == 'control' && session!.permissions.contains('adm-01.$operation');
  }

  ReportRequest request(String kind) {
    final now = appClock.now().toUtc();
    return ReportRequest(
      kind: kind,
      from: now.subtract(Duration(days: days)),
      to: now,
      cityId: city?.id,
    );
  }
}
