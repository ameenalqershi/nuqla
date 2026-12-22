import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/yemen_time.dart';

/// Statuses after which nothing more happens on a trip.
const endedTripStatuses = {'completed', 'cancelled', 'noShow'};

String tripStatusText(Trip trip) => switch (trip.status) {
  'searching' => 'قيد البحث',
  'assigned' || 'arriving' => 'الكابتن في الطريق',
  'arrived' => 'وصل الكابتن',
  'inProgress' => 'جارية',
  'completed' => 'مكتملة',
  'cancelled' => 'ملغاة',
  'noShow' => 'بلاغ عدم حضور',
  _ => 'غير متاحة',
};

/// Started minutes count as whole ones.
int wholeMinutes(int seconds) => (seconds + 59) ~/ 60;

/// Counts minutes the way Arabic does: one, two, three to ten, then the rest.
String minutesText(int minutes) => switch (minutes) {
  <= 0 => 'أقل من دقيقة',
  1 => 'دقيقة',
  2 => 'دقيقتان',
  <= 10 => '$minutes دقائق',
  _ => '$minutes دقيقة',
};

/// Short distances are read in metres.
String kilometersText(int meters) => meters < 1000 ? '$meters م' : '${(meters / 1000).toStringAsFixed(1)} كم';

/// What the meter of a finished trip counted. A lost meter counts no distance,
/// and the fare is then the booked estimate.
String measuredText(Trip trip) => switch ((trip.actualDistanceMeters, trip.actualDurationSeconds)) {
  (null, _) || (_, null) => 'غير متاح',
  (0, final seconds?) => 'لم تُقَس المسافة • ${minutesText(wholeMinutes(seconds))}',
  (final meters?, final seconds?) => '${kilometersText(meters)} • ${minutesText(wholeMinutes(seconds))}',
};

/// A trip's or invoice's reference as people read it: the server's full "NU-" or "NU-R-" and 32 hex digits
/// is shortened to its first eight, in capitals. Any other form is shown as it came.
String tripReference(String reference) {
  final full = RegExp(r'^(NU-(?:R-)?)([0-9a-fA-F]{32})$').firstMatch(reference.trim());
  return full == null ? reference : '${full[1]}${full[2]!.substring(0, 8).toUpperCase()}';
}

/// When a trip was booked, in Yemen time.
String tripDateText(DateTime bookedAt, {DateTime? now}) {
  final text = auditTime(bookedAt, now: now);
  return text.contains('•') ? text : 'اليوم • $text';
}
