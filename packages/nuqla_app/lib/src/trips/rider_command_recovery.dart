import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'rider_trip_checks.dart';
import 'trip_recovery.dart';

/// Finds out what became of a booking or a cancellation whose answer was lost.
/// It repeats the same command with its own key, reads the trip the server
/// really has, and clears the journal only when both agree.
final class RiderCommandRecovery {
  const RiderCommandRecovery({this.journal, this.cancellationJournal});

  final BookingJournal? journal;
  final CancellationJournal? cancellationJournal;

  /// The trip the server still runs for this rider, if there is one.
  Future<Trip?> running(NuqlaClient client, Session session, bool Function() current) =>
      findRecoverableTrip(client, session, (trip) => checkRiderTrip(trip, session.actorId), current: current);

  /// Recovers the exact command that was already authorised and never makes a
  /// new key. [onAbandoned] says that the server will never carry it out.
  Future<Trip?> booking(
    NuqlaClient client,
    Session session,
    PendingBooking pending,
    bool Function() current, {
    required void Function() onAbandoned,
  }) async {
    Trip replay;
    try {
      replay = await client.bookTrip(body: pending.request, idempotencyKey: pending.key);
    } on ApiException catch (e) {
      // Server checks the exact replay before quote expiration. An expired
      // uncommitted quote may be abandoned only after this definitive reply.
      if (!refusedWith(e, const ['quote_expired', 'coupon_unavailable'])) rethrow;
      if (!current()) throw StateError('Session changed');
      await journal!.clear(session.actorId);
      onAbandoned();
      return running(client, session, current);
    }
    checkRiderTrip(replay, session.actorId);
    if (replay.quote.id != pending.request.quoteId ||
        replay.paymentMethod.id != pending.request.paymentMethodId ||
        replay.pickup.id != pending.request.pickup.id ||
        replay.destination.id != pending.request.destination.id)
      throw const FormatException('Unexpected replay');
    final result = await client.getTrip(id: replay.id);
    checkRiderTrip(result, session.actorId);
    if (result.id != replay.id || result.version < replay.version || result.quote.id != replay.quote.id)
      throw const FormatException('Invalid replay revision');
    if (!current()) throw StateError('Session changed');
    await journal!.clear(session.actorId);
    return result;
  }

  // A replay must be attempted before interpreting the old quote's expiry.
  // Only a confirmed receipt or an authoritative no-longer-executable
  // outcome permits removing the persisted command.
  Future<Trip> cancellation(
    NuqlaClient client,
    Session session,
    PendingCancellation pending,
    bool Function() current,
  ) async {
    final q = pending.quote;
    Trip? replay;
    ApiException? refusal;
    if (!current()) throw StateError('Session changed');
    try {
      replay = await client.transitionTrip(
        id: q.tripId,
        body: TripAction(action: 'cancel', reasonCode: q.reasonCode, cancellationQuoteId: q.id),
        idempotencyKey: pending.key,
        ifMatch: '"${q.tripVersion}"',
      );
      checkRiderTrip(replay, session.actorId);
      if (replay.id != q.tripId ||
          replay.status != 'cancelled' ||
          replay.version != q.tripVersion + 1 ||
          replay.cancellationReasonCode != q.reasonCode ||
          replay.quote.id != pending.fareQuoteId)
        throw const FormatException('Invalid cancellation replay');
    } on ApiException catch (e) {
      // These replies are checked after server replay lookup. Never discard
      // on network errors, revoked access, key conflict or unknown response.
      if (e.statusCode != 412 &&
          !(e.statusCode == 409 && ['cancellation_quote_expired', 'invalid_trip_transition'].contains(e.problem?.code)))
        rethrow;
      refusal = e;
    }
    if (!current()) throw StateError('Session changed');
    final result = await client.getTrip(id: q.tripId);
    checkRiderTrip(result, session.actorId);
    if (!current() || result.id != q.tripId || result.quote.id != pending.fareQuoteId || result.version < q.tripVersion)
      throw const FormatException('Invalid cancellation recovery');
    if (replay != null) {
      if (result.version != replay.version ||
          result.status != 'cancelled' ||
          result.cancellationReasonCode != q.reasonCode)
        throw const FormatException('Cancellation receipt changed');
    } else {
      final obsolete = result.version > q.tripVersion;
      final expired = refusal?.statusCode == 409 && refusal?.problem?.code == 'cancellation_quote_expired';
      if (!obsolete && !expired) throw const FormatException('Cancellation outcome unresolved');
    }
    if (!current()) throw StateError('Session changed');
    await cancellationJournal!.clear(session.actorId);
    return result;
  }
}
