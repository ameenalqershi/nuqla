import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/error_message.dart';
import '../trips/trip_recovery.dart';
import 'captain_command.dart';

/// The trip after an order, and what to tell the captain about it.
final class CommandOutcome {
  const CommandOutcome(this.trip, this.message);
  final Trip? trip;
  final String? message;
}

/// Finds out what became of an order whose answer may have been lost. It sends
/// the same order again with its own key, reads the trip the server really has,
/// and clears the journal only when both agree. It holds no state of its own.
final class CaptainCommandReconciler {
  const CaptainCommandReconciler({this.cashJournal, this.commandJournal});

  final CashConfirmationJournal? cashJournal;
  final CaptainCommandJournal? commandJournal;

  Future<Trip> cash(
    NuqlaClient client,
    Session session,
    PendingCashConfirmation pending,
    bool Function() current,
  ) async {
    if (!current()) throw StateError('Session changed');
    TripCashConfirmation? receipt;
    try {
      receipt = await client.confirmCashReceipt(
        id: pending.tripId,
        idempotencyKey: pending.key,
        ifMatch: '"${pending.version}"',
      );
      if (receipt.tripId != pending.tripId ||
          receipt.amount.currency != 'YER' ||
          receipt.amount.minorUnits != pending.minorUnits)
        throw const FormatException('Invalid cash replay');
    } on ApiException catch (e) {
      // Nothing was confirmed: the electronic payment decides first.
      if (e.problem?.code == 'payment_pending' && current()) await cashJournal!.clear(session.actorId);
      if (e.statusCode != 412 && !(e.statusCode == 409 && e.problem?.code == 'state_conflict')) rethrow;
    }
    if (!current()) throw StateError('Session changed');
    final result = await client.getTrip(id: pending.tripId);
    checkOwnedTrip(result, session.actorId);
    if (!current() ||
        result.id != pending.tripId ||
        result.quote.id != pending.fareQuoteId ||
        result.status != 'completed' ||
        result.finalFare == null ||
        tripDue(result).minorUnits != pending.minorUnits ||
        // The rider paid another way first: the server refused the cash and the trip itself did not change.
        result.version <= pending.version && result.paymentMethod.kind == 'cash' ||
        !['pending', 'succeeded'].contains(result.paymentStatus) ||
        (receipt != null &&
            (result.paymentStatus != 'succeeded' ||
                (result.completedAt != null && receipt.confirmedAt.isBefore(result.completedAt!))))) {
      throw const FormatException('Cash confirmation outcome unresolved');
    }
    if (!current()) throw StateError('Session changed');
    await cashJournal!.clear(session.actorId);
    return result;
  }

  bool needsJourney(Trip result) =>
      activeTripStates.contains(result.status) || (result.status == 'completed' && result.paymentStatus == 'pending');

  Future<Trip> readTrip(
    NuqlaClient client,
    Session session,
    PendingCaptainCommand command,
    bool Function() current,
  ) async {
    if (!current()) throw StateError('Session changed');
    final result = await client.getTrip(id: command.tripId);
    checkOwnedTrip(result, session.actorId);
    if (!current() ||
        result.id != command.tripId ||
        (command.fareQuoteId != null && (result.quote.id != command.fareQuoteId || result.version < command.version)))
      throw const FormatException('Invalid command trip revision');
    return result;
  }

  Future<CommandOutcome> command(
    NuqlaClient client,
    Session session,
    PendingCaptainCommand command,
    String? code,
    bool Function() current,
  ) async {
    final offer = isAboutOffer(command.kind);
    final version = '"${command.version}"';
    Trip? receipt;
    ApiException? refusal;
    if (!current()) throw StateError('Session changed');
    try {
      if (command.kind == 'reject') {
        await client.rejectOffer(
          id: command.id,
          body: Reason(reasonCode: command.reason!),
          idempotencyKey: command.key,
          ifMatch: version,
        );
      } else {
        receipt = command.kind == 'accept'
            ? await client.acceptOffer(id: command.id, idempotencyKey: command.key, ifMatch: version)
            : await client.transitionTrip(
                id: command.id,
                body: TripAction(action: command.kind, startCode: code),
                idempotencyKey: command.key,
                ifMatch: version,
              );
        checkOwnedTrip(receipt, session.actorId);
        if (receipt.id != command.tripId ||
            receipt.status != stateAfter(command.kind) ||
            (!offer && (receipt.version != command.version + 1 || receipt.quote.id != command.fareQuoteId)))
          throw const FormatException('Invalid captain command receipt');
      }
    } on ApiException catch (e) {
      // Exact replay was checked server-side before these refusals. Do not
      // discard on access, network, unknown or key mismatch errors.
      final known = offer
          ? ['offer_expired', 'offer_already_taken', 'captain_unavailable', 'state_conflict']
          : [
              'state_conflict',
              if (command.kind == 'start') ...['start_code_invalid', 'start_code_expired'],
            ];
      if (command.kind == 'arrive' && missingTrip(e)) {
        final actual = await released(client, session, command.tripId, current);
        if (!current()) throw StateError('Session changed');
        await commandJournal!.clear(session.actorId);
        return CommandOutcome(actual, 'تغير إسناد الرحلة؛ تم تحديث الرحلات المسندة');
      }
      if (e.statusCode != 412 && !(e.statusCode == 409 && known.contains(e.problem?.code))) rethrow;
      refusal = e;
    }
    if (!current()) throw StateError('Session changed');
    Trip? result;
    if (offer && receipt == null) {
      // Rejected offers are not owned trips. A refusal can also mean the
      // accepted trip advanced past its replay revision. Scan owned state.
      result = await findRecoverableTrip(client, session, (t) => checkOwnedTrip(t, session.actorId), current: current);
    } else {
      try {
        result = await readTrip(client, session, command, current);
      } on ApiException catch (e) {
        if (!['accept', 'arrive'].contains(command.kind) || !missingTrip(e)) rethrow;
        final actual = await released(client, session, command.tripId, current);
        if (!current()) throw StateError('Session changed');
        await commandJournal!.clear(session.actorId);
        return CommandOutcome(actual, 'تغير إسناد الرحلة؛ تم تحديث الرحلات المسندة');
      }
      if (receipt != null &&
          (result.version < receipt.version ||
              result.quote.id != receipt.quote.id ||
              (result.version == receipt.version && result.status != receipt.status)))
        throw const FormatException('Command receipt and trip disagree');
      if (!offer && refusal?.statusCode == 412 && result.version <= command.version)
        throw const FormatException('Unresolved stale command');
      if (!offer && refusal != null && result.version == command.version) {
        final valid = switch (command.kind) {
          'arrive' => ['assigned', 'arriving'].contains(result.status),
          'start' || 'noShow' => result.status == 'arrived',
          'complete' => result.status == 'inProgress',
          _ => false,
        };
        if (!valid) throw const FormatException('Command state changed without revision');
      }
    }
    if (!current()) throw StateError('Session changed');
    await commandJournal!.clear(session.actorId);
    // An offer that is gone is not a failed edit: the next screen says so itself.
    final gone = offer && result == null && refusal?.problem?.code != 'captain_unavailable';
    return CommandOutcome(result, refusal == null || gone ? null : errorMessage(refusal));
  }

  bool missingTrip(ApiException e) => e.statusCode == 404 && e.problem?.code == 'not_found';

  // A former captain must not retain passenger/trip information. A missing
  // owned pre-arrival trip alone is insufficient to infer a completed release:
  // reconcile the complete owned collection and the current fleet state.
  Future<Trip?> released(NuqlaClient client, Session session, String oldId, bool Function() current) async {
    final actual = await findRecoverableTrip(
      client,
      session,
      (t) => checkOwnedTrip(t, session.actorId),
      current: current,
    );
    if (!current()) throw StateError('Session changed');
    if (actual?.id == oldId) throw const FormatException('Inconsistent released assignment');
    if (actual != null) return actual;
    final duty = await client.getCaptain();
    if (!current() || duty.id != session.actorId || !['online', 'offline', 'break'].contains(duty.availability))
      throw const FormatException('Assignment release not confirmed');
    return null;
  }
}
