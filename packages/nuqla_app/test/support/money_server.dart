import 'dart:convert';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

import 'trip_server.dart' show uuid;

const riderId = '11111111-1111-4111-8111-111111111111';
const friendId = '44444444-4444-4444-8444-444444444444';
const captainId = '22222222-2222-4222-8222-222222222222';
const otherCaptainId = '33333333-3333-4333-8333-333333333333';
const clerkId = '55555555-5555-4555-8555-555555555555';
const reviewerId = '66666666-6666-4666-8666-666666666666';
const walletMethodId = '7a3c1e52-0d6e-4c1b-9a53-1d8f5a0c0001';
const providerId = '7a3c1e52-0d6e-4c1b-9a53-1d8f5a0c0002';

Money yer(int minor) => Money(minorUnits: minor, currency: 'YER');

/// One request the server answered.
final class MoneyCall {
  MoneyCall(this.actor, this.method, this.path, this.key, this.ifMatch, this.body);
  final String actor, method, path;
  final String? key, ifMatch;
  final Map<String, dynamic>? body;
}

/// A stateful stand-in for the NUQLA money API. Balances live here and move only
/// by the apps' requests: available and held per person, a provider that answers
/// a payment after a few questions, withdrawals held at once, and weekly cash
/// settlements that one staff member proposes and another approves. A repeated
/// Idempotency-Key replays the first answer; nothing is ever applied twice.
final class MoneyServer {
  static const tokens = {
    'rider-token': riderId, 'friend-token': friendId, 'captain-token': captainId,
    'other-captain-token': otherCaptainId, 'clerk-token': clerkId, 'reviewer-token': reviewerId,
  };

  final available = <String, int>{riderId: 0, friendId: 0, captainId: 50000, otherCaptainId: 0};
  final held = <String, int>{captainId: 0, otherCaptainId: 0};
  final calls = <MoneyCall>[];
  final loseReply = <String>{};
  final _replays = <String, (String, int, String)>{};
  // The server charges no top-up fee today (RiderPaymentService.QuoteTopUpAsync), so total == amount.
  int topUpFee = 0;

  /// How many reads of a pending payment pass before the provider answers.
  int providerDelay = 2;
  String providerAnswer = 'succeeded';
  final payments = <String, Map<String, dynamic>>{};
  final _reads = <String, int>{};
  final quotes = <String, (int amount, int fee, DateTime expires)>{};
  final transferQuotes = <String, (String to, int amount)>{};
  final usedQuotes = <String>{};
  final tripsDue = <String, int>{uuid(800): 12000};
  final paidTrips = <String>{};
  final payoutAccounts = <String, PayoutMethod>{};
  final withdrawals = <String, Withdrawal>{};
  final withdrawalOwner = <String, String>{};
  late Settlement settlement = Settlement(
    id: uuid(900), captainId: captainId, gross: yer(400000), commission: yer(50000), net: yer(350000),
    status: 'pending', version: 1, cashCollected: yer(400000),
    periodFrom: DateTime.utc(2026, 12, 7), periodTo: DateTime.utc(2026, 12, 14), referenceNumber: 'ST-1',
    discount: yer(5000), bonus: yer(0), due: yer(45000), dueTo: 'company');
  bool leakOtherCaptainSettlement = false;
  int collections = 0;
  int _ids = 1000;

  String _id() => uuid(++_ids);
  late final transport = MockClient(_handle);
  NuqlaClient clientFor(String token) =>
      NuqlaClient(baseUri: Uri.parse('https://api.test'), accessToken: () async => token, transport: transport);

  Iterable<MoneyCall> writes(String pathPart) => calls.where((c) => c.method != 'GET' && c.path.contains(pathPart));

  http.Response _json(Object value, [int status = 200]) =>
      http.Response(jsonEncode(value), status, headers: {'content-type': 'application/json; charset=utf-8'});
  http.Response _problem(int status, String code) => http.Response(
      jsonEncode(Problem(typeValue: 'https://api.test/errors/$code', title: code, status: status, code: code, traceId: 't').toJson()),
      status, headers: {'content-type': 'application/problem+json; charset=utf-8'});

  Wallet _wallet(String actor) => Wallet(id: uuid(actor.hashCode.abs() % 100000), available: yer(available[actor] ?? 0),
      held: yer(held[actor] ?? 0), version: 1, updatedAt: DateTime.now().toUtc(), mode: 'sandbox');

  Future<http.Response> _handle(http.Request r) async {
    final actor = tokens[r.headers['authorization']?.replaceFirst('Bearer ', '')];
    if (actor == null) return _problem(401, 'unauthorized');
    final body = r.body.isEmpty ? null : jsonDecode(r.body) as Map<String, dynamic>;
    final key = r.headers['idempotency-key'];
    calls.add(MoneyCall(actor, r.method, r.url.path, key, r.headers['if-match'], body));
    if (r.method == 'GET') return _read(actor, r.url);
    final fingerprint = '${r.method} ${r.url.path} ${r.headers['if-match']} ${r.body}';
    final stored = key == null ? null : _replays['$actor|$key'];
    if (stored != null) {
      if (stored.$1 != fingerprint) return _problem(409, 'idempotency_conflict');
      return _deliver(r.url.path, http.Response(stored.$3, stored.$2, headers: {'content-type': 'application/json; charset=utf-8'}));
    }
    final response = _write(actor, r.method, r.url.pathSegments.skip(2).toList(), body, r.headers['if-match']);
    if (key != null && response.statusCode < 300) _replays["$actor|$key"] = (fingerprint, response.statusCode, response.body);
    return _deliver(r.url.path, response);
  }

  http.Response _deliver(String path, http.Response response) {
    final lost = loseReply.where(path.endsWith).firstOrNull;
    if (lost != null && response.statusCode < 300) {
      loseReply.remove(lost);
      throw http.ClientException('Connection closed before the reply arrived');
    }
    return response;
  }

  http.Response _read(String actor, Uri url) {
    final s = url.pathSegments.skip(2).toList();
    switch (s) {
      case ['payment-methods']:
        return _json(const PaymentMethodPage(items: [
          PaymentMethod(id: '8434293b-ae71-4edc-b9fa-1b9348ae078e', kind: 'cash', label: 'نقداً', enabled: true),
          PaymentMethod(id: walletMethodId, kind: 'wallet', label: 'محفظة نقلة', enabled: true),
        ]).toJson());
      case ['payment-providers', 'available']:
        return _json(const RiderPaymentProviderPage(items: [
          RiderPaymentProvider(id: providerId, name: 'مزود تجريبي', enabled: true),
          RiderPaymentProvider(id: '7a3c1e52-0d6e-4c1b-9a53-1d8f5a0c0003', name: 'مزود متوقف', enabled: false),
        ]).toJson());
      case ['wallet']:
        return _json(_wallet(actor).toJson());
      case ['payments', final id]:
        final p = payments[id];
        if (p == null || p['owner'] != actor) return _problem(404, 'not_found');
        // The provider answers after a few questions; the money is credited once, when it does.
        if (p['status'] == 'pending' && (_reads[id] = (_reads[id] ?? 0) + 1) > providerDelay) _finish(id, providerAnswer);
        return _json(_intent(id).toJson());
      case ['payout-methods']:
        return _json(PayoutMethodPage(items: [
          for (final e in payoutAccounts.entries) if (e.key.startsWith('$actor|')) e.value,
        ]).toJson());
      case ['withdrawals']:
        return _json(WithdrawalPage(items: [
          for (final e in withdrawals.entries) if (withdrawalOwner[e.key] == actor) e.value,
        ]).toJson());
      case ['withdrawals', final id]:
        if (withdrawalOwner[id] != actor) return _problem(404, 'not_found');
        return _json(withdrawals[id]!.toJson());
      case ['settlements']:
        final mine = actor == captainId || actor == clerkId || actor == reviewerId;
        return _json(SettlementPage(items: [
          if (mine) settlement,
          if (leakOtherCaptainSettlement) Settlement(id: uuid(901), captainId: otherCaptainId, gross: yer(1), commission: yer(0),
              net: yer(1), status: 'pending', version: 1, cashCollected: yer(1), periodFrom: DateTime.utc(2026, 12, 7),
              periodTo: DateTime.utc(2026, 12, 14), referenceNumber: 'ST-X'),
        ]).toJson());
      case ['settlements', final id]:
        if (id != settlement.id || actor == otherCaptainId || actor == riderId) return _problem(404, 'not_found');
        return _json(settlement.toJson());
    }
    throw StateError('Unexpected read ${url.path}');
  }

  void _finish(String id, String status) {
    final p = payments[id]!;
    p['status'] = status;
    p['version'] = (p['version'] as int) + 1;
    if (status != 'succeeded') return;
    final owner = p['owner'] as String;
    switch (p['kind']) {
      case 'topUp':
        available[owner] = available[owner]! + (p['amount'] as int);
      case 'fare':
        paidTrips.add(p['tripId'] as String);
    }
  }

  PaymentIntent _intent(String id) {
    final p = payments[id]!;
    return PaymentIntent(id: id, reference: 'PAY-$id'.substring(0, 12), amount: yer(p['amount'] as int), status: p['status'] as String,
        updatedAt: DateTime.now().toUtc(), version: p['version'] as int, kind: p['kind'] as String,
        fee: p['fee'] == null ? null : yer(p['fee'] as int), total: p['fee'] == null ? null : yer((p['amount'] as int) + (p['fee'] as int)),
        tripId: p['tripId'] as String?, failureCode: p['status'] == 'failed' ? 'declined' : null);
  }

  String _newPayment(String owner, String kind, int amount, {int? fee, String? tripId, String status = 'pending'}) {
    final id = _id();
    payments[id] = {'owner': owner, 'kind': kind, 'amount': amount, 'fee': fee, 'tripId': tripId, 'status': status, 'version': 1};
    return id;
  }

  http.Response _write(String actor, String method, List<String> s, Map<String, dynamic>? body, String? ifMatch) {
    switch (s) {
      case ['wallet', 'top-up-quotes']:
        final amount = (body!['amount'] as Map)['minorUnits'] as int;
        if (amount <= 0) return _problem(400, 'validation_failed');
        final id = _id();
        quotes[id] = (amount, topUpFee, DateTime.now().toUtc().add(const Duration(minutes: 5)));
        return _json(TopUpQuote(id: id, amount: yer(amount), fee: yer(topUpFee), total: yer(amount + topUpFee),
            expiresAt: quotes[id]!.$3).toJson());
      case ['wallet', 'top-ups']:
        final q = quotes[body!['quoteId']];
        if (q == null || !usedQuotes.add(body['quoteId'] as String)) return _problem(409, 'state_conflict');
        return _json(_intent(_newPayment(actor, 'topUp', q.$1, fee: q.$2)).toJson());
      case ['wallet', 'transfer-quotes']:
        final phone = body!['recipientPhone'] as String;
        final amount = (body['amount'] as Map)['minorUnits'] as int;
        final to = phone == '+967770000044' ? friendId : null;
        if (to == null) return _problem(404, 'not_found');
        if (to == actor) return _problem(409, 'state_conflict');
        final id = _id();
        transferQuotes[id] = (to, amount);
        return _json(TransferQuote(id: id, recipientDisplayName: 'ص***', maskedRecipient: '•••• 044', amount: yer(amount),
            fee: yer(0), total: yer(amount), expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 2))).toJson());
      case ['wallet', 'transfers']:
        final id = body!['quoteId'] as String;
        final q = transferQuotes[id];
        if (q == null || !usedQuotes.add(id)) return _problem(409, 'state_conflict');
        if (available[actor]! < q.$2) { usedQuotes.remove(id); return _problem(409, 'insufficient_balance'); }
        available[actor] = available[actor]! - q.$2;
        available[q.$1] = available[q.$1]! + q.$2;
        return _json(TransferReceipt(id: _id(), amount: yer(q.$2), status: 'completed', createdAt: DateTime.now().toUtc()).toJson());
      case ['payments']:
        final trip = body!['tripId'] as String;
        final amount = (body['amount'] as Map)['minorUnits'] as int;
        if (tripsDue[trip] != amount) return _problem(409, 'state_conflict');
        if (paidTrips.contains(trip)) return _problem(409, 'state_conflict');
        if (body['paymentMethodId'] == walletMethodId) {
          if (available[actor]! < amount) return _problem(409, 'insufficient_balance');
          available[actor] = available[actor]! - amount;
          paidTrips.add(trip);
          return _json(_intent(_newPayment(actor, 'fare', amount, tripId: trip, status: 'succeeded')).toJson());
        }
        return _json(_intent(_newPayment(actor, 'fare', amount, tripId: trip)).toJson());
      case ['payout-methods']:
        final phone = body!['accountPhone'] as String;
        final id = _id();
        final account = PayoutMethod(id: id, providerId: body['providerId'] as String, label: 'مزود تجريبي',
            maskedAccount: '•••• ${phone.substring(phone.length - 3)}', active: true, version: 1);
        payoutAccounts['$actor|$id'] = account;
        return _json(account.toJson());
      case ['withdrawals']:
        final amount = (body!['amount'] as Map)['minorUnits'] as int;
        if (!payoutAccounts.containsKey('$actor|${body['payoutMethodId']}')) return _problem(404, 'not_found');
        if (amount <= 0 || available[actor]! < amount) return _problem(409, 'insufficient_balance');
        available[actor] = available[actor]! - amount;
        held[actor] = held[actor]! + amount;
        final id = _id();
        withdrawals[id] = Withdrawal(id: id, amount: yer(amount), status: 'pending', version: 1, referenceNumber: 'W-$_ids');
        withdrawalOwner[id] = actor;
        return _json(withdrawals[id]!.toJson());
      case ['settlements', final id, 'approval-requests']:
        if (actor != clerkId) return _problem(403, 'forbidden');
        if (id != settlement.id || ifMatch != '${settlement.version}') return _problem(412, 'version_conflict');
        if (settlement.status != 'pending' || settlement.pendingApproval != null) return _problem(409, 'state_conflict');
        final approval = Approval(id: uuid(950), actionType: 'settlement', resourceId: id, requesterId: actor, status: 'pending',
            version: 1, commandDigest: 'c' * 64, expiresAt: DateTime.now().toUtc().add(const Duration(days: 1)),
            resourceVersion: settlement.version);
        settlement = _settlement(version: settlement.version + 1, approval: approval);
        return _json(approval.toJson());
      case ['approvals', final id, 'decision']:
        final waiting = settlement.pendingApproval;
        if (waiting == null || waiting.id != id || ifMatch != '${waiting.version}') return _problem(412, 'version_conflict');
        if (waiting.requesterId == actor) return _problem(403, 'forbidden');
        if (body!['commandDigest'] != waiting.commandDigest) return _problem(409, 'state_conflict');
        final approve = body['decision'] == 'approve';
        settlement = _settlement(version: settlement.version + 1, status: approve ? 'approved' : 'pending', approval: null);
        return _json(Approval(id: id, actionType: waiting.actionType, resourceId: waiting.resourceId, requesterId: waiting.requesterId,
            status: approve ? 'approved' : 'rejected', version: 2, commandDigest: waiting.commandDigest,
            expiresAt: waiting.expiresAt, resourceVersion: waiting.resourceVersion).toJson());
      case ['settlements', final id, 'decision']:
        if (id != settlement.id || ifMatch != '${settlement.version}') return _problem(412, 'version_conflict');
        if (settlement.status != 'approved') return _problem(409, 'state_conflict');
        collections++;
        settlement = _settlement(version: settlement.version + 1, status: 'paid',
            method: body!['collectionMethod'] as String, reference: body['externalReference'] as String);
        return _json(settlement.toJson());
    }
    throw StateError('Unexpected write $method /${s.join('/')}');
  }

  /// Pays out or refuses a held withdrawal, as staff and the provider would.
  void finishWithdrawal(String id, {required bool paid}) {
    final owner = withdrawalOwner[id]!, w = withdrawals[id]!;
    held[owner] = held[owner]! - w.amount.minorUnits;
    if (!paid) available[owner] = available[owner]! + w.amount.minorUnits;
    withdrawals[id] = Withdrawal(id: id, amount: w.amount, status: paid ? 'succeeded' : 'rejected', version: w.version + 1,
        referenceNumber: w.referenceNumber, reasonCode: paid ? null : 'account_mismatch');
  }

  Settlement _settlement({required int version, String? status, Approval? approval, String? method, String? reference}) {
    final s = settlement;
    return Settlement(id: s.id, captainId: s.captainId, gross: s.gross, commission: s.commission, net: s.net,
        status: status ?? s.status, version: version, cashCollected: s.cashCollected, periodFrom: s.periodFrom,
        periodTo: s.periodTo, referenceNumber: s.referenceNumber, discount: s.discount, bonus: s.bonus, due: s.due, dueTo: s.dueTo,
        pendingApproval: approval, collectionMethod: method, externalReference: reference,
        paidAt: status == 'paid' ? DateTime.now().toUtc() : null);
  }
}
