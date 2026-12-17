import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// Every page of one list, in order. A repeated cursor is a broken server, not an endless loop.
Future<List<T>> everyPage<T>(Future<(List<T>, String?)> Function(String? cursor) read, {int pages = 20}) async {
  final all = <T>[];
  String? cursor;
  for (var i = 0; i < pages; i++) {
    final (items, next) = await read(cursor);
    all.addAll(items);
    if (next == null) return all;
    if (next == cursor || items.isEmpty) throw const FormatException('Invalid page');
    cursor = next;
  }
  return all;
}

/// Amounts are typed in whole rials, in Arabic or Latin digits.
Money? readRials(String typed) {
  final digits = typed.replaceAllMapped(RegExp('[٠-٩]'), (m) => '${m[0]!.codeUnitAt(0) - 0x660}').replaceAll(RegExp(r'[,٬\s]'), '');
  final rials = RegExp(r'^[0-9]{1,9}$').hasMatch(digits) ? int.parse(digits) : 0;
  return rials > 0 ? Money(minorUnits: rials * 100, currency: 'YER') : null;
}

bool validMoney(Money? m) => m == null || m.currency == 'YER' && m.minorUnits >= 0;

/// The session fence every money screen shares: an answer for an older session, or an
/// older question, never reaches the screen, and a lost reply is repeated as the same command.
base class MoneyDesk extends ChangeNotifier {
  MoneyDesk(this.auth, this.client) : _session = auth.session { auth.addListener(_sessionChanged); }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  int _generation = 0;
  bool _disposed = false, busy = false;
  String? error;
  (String, String)? _sent;

  bool get live => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session);
  bool isRole(String role) => live && _session!.role == role;
  bool may(String permission) => isRole('control') && _session!.permissions.contains(permission);
  String? get me => live ? _session!.actorId : null;

  Future<bool> run(Future<void Function()> Function(NuqlaClient) work) async {
    if (!live || busy) return false;
    final session = _session!, generation = ++_generation;
    bool current() => !_disposed && generation == _generation && identical(session, _session);
    busy = true; error = null; tell();
    try {
      final apply = await work(client(session));
      if (!current()) return false;
      apply();
      return true;
    } catch (e) {
      if (current()) error = errorMessage(e);
      return false;
    } finally {
      if (current()) { busy = false; tell(); }
    }
  }

  Future<bool> command<T>(String what, Future<T> Function(NuqlaClient, String key) send, void Function(T) apply) {
    if (busy) return Future.value(false);
    if (_sent?.$2 != what) _sent = (newRequestKey(), what);
    final key = _sent!.$1;
    return run((api) async {
      try {
        final value = await send(api, key);
        return () { _sent = null; apply(value); };
      } on ApiException catch (e) {
        if (e.statusCode < 500) _sent = null;
        rethrow;
      }
    });
  }

  void tell() { if (!_disposed) notifyListeners(); }
  /// Everything that belongs to one person.
  @protected
  void forget() {}

  void _sessionChanged() {
    final value = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(value, _session)) return;
    _session = value; ++_generation; _sent = null; busy = false; error = null;
    forget();
    notifyListeners();
  }

  @override
  void dispose() { _disposed = true; ++_generation; auth.removeListener(_sessionChanged); super.dispose(); }
}

/// A finished trip the rider has not paid yet.
typedef UnpaidTrip = ({String id, Money due});

/// The rider's money: top-up, transfer, paying a finished trip and tips. Nothing is
/// credited here; the server decides and this asks until the answer is final.
final class RiderMoney extends MoneyDesk {
  RiderMoney(super.auth, super.client);
  List<RiderPaymentProvider> providers = const [];
  RiderPaymentProvider? provider;
  PaymentMethod? wallet;
  Money? balance;
  bool sandbox = false;
  TopUpQuote? quote;
  /// The gateway the quote was priced for.
  String? quotedProvider;
  TransferQuote? transfer;
  PaymentIntent? payment;
  PaymentReceipt? receipt;
  Preferences? preferences;
  /// Set while screens 22 and 23 pay a trip instead of topping up.
  UnpaidTrip? trip;
  Timer? _watch;

  Iterable<RiderPaymentProvider> get open => providers.where((p) => p.enabled);

  Future<bool> load() => run((api) async {
    final methods = await api.listPaymentMethods();
    final page = await api.listAvailablePaymentProviders();
    final mine = await api.getWallet();
    if (!validMoney(mine.available)) throw const FormatException('Invalid wallet');
    return () {
      wallet = methods.items.where((m) => m.kind == 'wallet' && m.enabled).firstOrNull;
      providers = List.unmodifiable(page.items);
      balance = mine.available; sandbox = mine.mode == 'sandbox';
      provider = open.where((p) => p.id == provider?.id).firstOrNull ?? open.firstOrNull;
    };
  });

  Future<bool> loadPreferences() => run((api) async { final p = await api.getPreferences(); return () => preferences = p; });
  Future<bool> saveTip(int basisPoints) {
    final p = preferences;
    if (p == null) return Future.value(false);
    return run((api) async {
      final saved = await api.updatePreferences(body: Preferences(language: p.language, pushEnabled: p.pushEnabled,
          marketingEnabled: p.marketingEnabled, autoTipBasisPoints: basisPoints));
      return () => preferences = saved;
    });
  }

  Future<bool> ask(Money amount) {
    final chosen = provider;
    if (chosen == null) return Future.value(false);
    quote = null;
    return run((api) async {
      final q = await api.quoteTopUp(body: TopUpQuoteRequest(amount: amount, paymentMethodId: chosen.id));
      if (q.amount.minorUnits != amount.minorUnits || !validMoney(q.fee) || !validMoney(q.total) ||
          q.total.minorUnits != q.amount.minorUnits + q.fee.minorUnits) throw const FormatException('Invalid quote');
      return () { quote = q; quotedProvider = chosen.id; };
    });
  }

  Future<bool> topUp() {
    final q = quote;
    if (q == null) return Future.value(false);
    return command('top:${q.id}', (api, key) => api.createTopUp(body: TopUpRequest(quoteId: q.id), idempotencyKey: key), (p) { payment = _checked(p, q.total); quote = null; });
  }

  Future<bool> pay(String methodId) {
    final t = trip;
    if (t == null) return Future.value(false);
    return command('pay:${t.id}:$methodId', (api, key) => api.createPayment(body: PaymentRequest(tripId: t.id, paymentMethodId: methodId, amount: t.due), idempotencyKey: key),
        (p) => payment = _checked(p, t.due));
  }

  Future<bool> tip(String tripId, Money amount) => command('tip:$tripId:${amount.minorUnits}',
      (api, key) => api.createTip(body: TipRequest(tripId: tripId, amount: amount), idempotencyKey: key), (p) => _checked(p, amount));

  PaymentIntent _checked(PaymentIntent p, Money amount) {
    if (p.amount.currency != amount.currency || p.amount.minorUnits != amount.minorUnits) throw const FormatException('Another payment');
    return p;
  }

  Future<bool> askTransfer(String phone, Money amount, String? note) {
    transfer = null;
    return run((api) async {
      final q = await api.quoteTransfer(body: TransferQuoteRequest(recipientPhone: phone, amount: amount, notes: note));
      if (q.amount.minorUnits != amount.minorUnits || !validMoney(q.fee) || !validMoney(q.total)) throw const FormatException('Invalid quote');
      return () => transfer = q;
    });
  }

  Future<bool> send() {
    final q = transfer;
    if (q == null) return Future.value(false);
    return command('send:${q.id}', (api, key) => api.transferFunds(body: TransferRequest(quoteId: q.id), idempotencyKey: key), (_) => transfer = null);
  }

  Future<bool> refresh() {
    final id = payment?.id;
    if (id == null) return Future.value(false);
    return run((api) async {
      final p = await api.getPayment(id: id);
      if (p.id != id) throw const FormatException('Another payment');
      return () => payment = p;
    });
  }

  Future<bool> loadReceipt() {
    final id = payment?.id;
    if (id == null) return Future.value(false);
    receipt = null;
    return run((api) async {
      final r = await api.getPaymentReceipt(id: id);
      if (r.paymentId != id) throw const FormatException('Another payment');
      return () => receipt = r;
    });
  }

  /// Asks until the provider's answer is final. A failed question is simply asked again.
  void watch(Duration every, void Function() done) {
    unwatch();
    _watch = Timer.periodic(every, (timer) async {
      if (busy) return;
      await refresh();
      if (!timer.isActive || payment?.status == 'pending') return;
      unwatch();
      done();
    });
  }
  void unwatch() { _watch?.cancel(); _watch = null; }

  @override
  void forget() {
    unwatch(); providers = const []; provider = null; wallet = null; balance = null; sandbox = false; quote = null; transfer = null;
    payment = null; receipt = null; preferences = null; trip = null;
  }
  @override
  void dispose() { unwatch(); super.dispose(); }
}

/// The captain's withdrawals. The amount is held at once and leaves only when the provider paid it.
final class CaptainMoney extends MoneyDesk {
  CaptainMoney(super.auth, super.client);
  List<RiderPaymentProvider> providers = const [];
  List<PayoutMethod> accounts = const [];
  /// A saved account, or a provider for a new one.
  PayoutMethod? account;
  RiderPaymentProvider? provider;
  Money? balance;
  List<Withdrawal> rows = const [];
  String? next;
  bool loaded = false;
  Withdrawal? selected;

  Future<bool> load() => run((api) async {
    final mine = await api.getWallet();
    final open = await api.listAvailablePaymentProviders();
    final saved = await everyPage((c) async { final p = await api.listPayoutMethods(cursor: c, limit: 100); return (p.items, p.nextCursor); });
    if (!validMoney(mine.available)) throw const FormatException('Invalid wallet');
    return () {
      balance = mine.available;
      providers = List.unmodifiable(open.items.where((p) => p.enabled));
      accounts = List.unmodifiable(saved.where((a) => a.active));
      account = accounts.where((a) => a.id == account?.id).firstOrNull ?? (provider == null ? accounts.firstOrNull : null);
      provider = account != null ? null : providers.where((p) => p.id == provider?.id).firstOrNull ?? providers.firstOrNull;
    };
  });

  void choose({PayoutMethod? saved, RiderPaymentProvider? other}) { account = saved; provider = saved == null ? other : null; tell(); }

  /// Corrects the number of a saved account. The server refuses while a withdrawal to it is open.
  Future<bool> rename(PayoutMethod old, String phone) => run((api) async {
    final fixed = await api.updatePayoutMethod(id: old.id, ifMatch: '"${old.version ?? 1}"', body: PayoutMethodInput(providerId: old.providerId, accountPhone: phone));
    return () { accounts = List.unmodifiable([for (final a in accounts) a.id == old.id ? fixed : a]); account = fixed; provider = null; };
  });

  Future<bool> request(Money amount, String? phone) async {
    if (account == null) {
      final p = provider;
      if (p == null || phone == null) return false;
      if (!await command('account:${p.id}:$phone', (api, key) => api.createPayoutMethod(body: PayoutMethodInput(providerId: p.id, accountPhone: phone), idempotencyKey: key),
          (a) { account = a; provider = null; accounts = List.unmodifiable([a, ...accounts.where((x) => x.id != a.id)]); })) return false;
    }
    final to = account!;
    return command('out:${to.id}:${amount.minorUnits}', (api, key) => api.requestWithdrawal(body: WithdrawalRequest(amount: amount, payoutMethodId: to.id), idempotencyKey: key),
        (w) => selected = w);
  }

  Future<bool> list({bool more = false}) {
    final cursor = more ? next : null, before = more ? rows : const <Withdrawal>[];
    return run((api) async {
      final page = await api.listWithdrawals(cursor: cursor, limit: 12);
      return () { rows = List.unmodifiable([...before, ...page.items]); next = page.nextCursor; loaded = true; };
    });
  }

  Future<bool> open(Withdrawal row) => run((api) async {
    final w = await api.getWithdrawal(id: row.id);
    if (w.id != row.id) throw const FormatException('Another withdrawal');
    return () => selected = w;
  });

  @override
  void forget() { providers = const []; accounts = const []; account = null; provider = null; balance = null; rows = const []; next = null; loaded = false; selected = null; }
}
