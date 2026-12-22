import 'package:nuqla_api_client/nuqla_api_client.dart';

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

String kilometersText(int meters) => '${(meters / 1000).toStringAsFixed(1)} كم';

/// A trip's reference as people read it: the server's full "NU-" and 32 hex digits
/// is shortened to its first eight, in capitals. Any other form is shown as it came.
String tripReference(String reference) {
  final full = RegExp(r'^NU-([0-9a-fA-F]{32})$').firstMatch(reference.trim());
  return full == null ? reference : 'NU-${full[1]!.substring(0, 8).toUpperCase()}';
}
