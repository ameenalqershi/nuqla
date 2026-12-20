import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:convert';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// No trip state is inferred from local storage. This journal stores only the
/// exact previously authorized booking command and key, not the session token.
final class PendingBooking {
  const PendingBooking(this.request,this.key);
  final BookingRequest request;
  final String key;
  Map<String,dynamic> toJson()=>{'request':request.toJson(),'key':key};
  factory PendingBooking.fromJson(Map<String,dynamic> json) {
    final key=json['key'] as String;
    if (!RegExp(r'^[!-~]{16,128}$').hasMatch(key)) throw const FormatException('Invalid booking journal');
    return PendingBooking(BookingRequest.fromJson(json['request'] as Map<String,dynamic>),key);
  }
}
abstract interface class BookingJournal {
  Future<PendingBooking?> read(String actor);
  Future<void> write(String actor,PendingBooking value);
  Future<void> clear(String actor);
}
final class SecureBookingJournal implements BookingJournal {
  SecureBookingJournal(Uri server):_namespace=Uri.encodeComponent(server.toString());
  final String _namespace;
  final _storage=const FlutterSecureStorage(aOptions:AndroidOptions(encryptedSharedPreferences:true));
  String _key(String actor) {
    if(!RegExp(r'^[0-9a-fA-F-]{36}$').hasMatch(actor))throw const FormatException('Invalid actor');
    return 'nuqla.booking.rider.$_namespace.$actor';
  }
  @override
  Future<PendingBooking?> read(String actor) async {
    final value=await _storage.read(key:_key(actor));
    return value==null?null:PendingBooking.fromJson(jsonDecode(value) as Map<String,dynamic>);
  }
  @override
  Future<void> write(String actor,PendingBooking value)=>_storage.write(key:_key(actor),value:jsonEncode(value.toJson()));
  @override
  Future<void> clear(String actor)=>_storage.delete(key:_key(actor));
}

/// What the rider pays the captain: the fare less the discount the company bears.
/// Before completion it is the quoted fare; the discount never exceeds the fare.
Money tripDue(Trip trip) {
  final fare=trip.finalFare??trip.quote.amount,discount=trip.discount?.minorUnits??0;
  return Money(minorUnits:fare.minorUnits-(discount>fare.minorUnits?fare.minorUnits:discount),currency:fare.currency);
}
bool receiptMatches(TripReceipt receipt,Trip trip)=>
    receipt.fare.minorUnits==trip.finalFare!.minorUnits&&receipt.waitingFee.minorUnits==0&&receipt.tip.minorUnits>=0&&(receipt.tip.minorUnits==0||receipt.paymentMethod.kind!='cash')&&
    receipt.paid.minorUnits==tripDue(trip).minorUnits+receipt.tip.minorUnits&&receipt.discount.minorUnits==receipt.fare.minorUnits-tripDue(trip).minorUnits;
/// Trips are booked in cash. Once finished, the server may report that the rider paid another way.
bool validPayment(Trip trip)=>trip.paymentMethod.kind=='cash'||['wallet','provider'].contains(trip.paymentMethod.kind)&&
    trip.status=='completed'&&['succeeded','refunded'].contains(trip.paymentStatus);
bool samePayment(Trip now,Trip before)=>now.paymentMethod.id==before.paymentMethod.id||
    before.paymentMethod.kind=='cash'&&before.paymentStatus=='pending'&&now.paymentMethod.kind!='cash'&&validPayment(now);
bool validDiscount(Trip trip)=>trip.discount==null||trip.discount!.currency=='YER'&&trip.discount!.minorUnits>=0;

const activeTripStates=['searching','assigned','arriving','arrived','inProgress'];
/// How far back a captain's unconfirmed cash trip is looked for when the app opens.
const unpaidLookback=Duration(days:14);

/// Query exact states in lifecycle order, not a locally remembered screen.
/// Validate every returned row and re-read the selected trip before use.
/// Cap each page walk; never treat an incomplete scan as absence.
Future<Trip?> findRecoverableTrip(NuqlaClient api,Session session,
    void Function(Trip) validate,{required bool Function() current,DateTime Function()? now}) async {
  final candidates=<String,Trip>{};
  Future<void> scan(String status,{DateTime? from}) async {
    String? cursor;
    final seen=<String>{};
    for(var i=0;i<10;i++) {
      if(!current())throw StateError('Session changed');
      final page=await api.listTrips(status:status,limit:100,cursor:cursor,from:from);
      if(!current())throw StateError('Session changed');
      for(final trip in page.items) {
        if(trip.status!=status||!seen.add(trip.id))throw const FormatException('Inconsistent trip page');
        final candidate=activeTripStates.contains(status) || (session.role=='captain' && status=='completed' &&
            trip.paymentStatus=='pending' && trip.finalFare!=null && trip.finalFare!.minorUnits>0);
        // A finished trip that is already paid is history; only what is resumed must be exact.
        if(candidate||status!='completed')validate(trip);
        if(candidate) {
          final old=candidates[trip.id];
          if(old==null||trip.version>=old.version)candidates[trip.id]=trip;
        }
      }
      final next=page.nextCursor;
      if(next==null)return;
      if(next==cursor||page.items.isEmpty)throw const FormatException('Invalid trip cursor');
      cursor=next;
    }
    throw const FormatException('Recovery scan incomplete');
  }
  for(final state in activeTripStates) {
    if(session.role=='captain'&&state=='searching')continue;
    await scan(state);
  }
  if(candidates.length>1)throw const FormatException('Multiple active trips require reconciliation');
  // Cash is confirmed at the end of the trip, so an unconfirmed one is recent. Looking back
  // [unpaidLookback] keeps the scan short for a captain with years of trips.
  if(candidates.isEmpty && session.role=='captain') {
    await scan('completed',from:(now??appClock.now)().toUtc().subtract(unpaidLookback));
  }
  if(candidates.length>1)throw const FormatException('Multiple unpaid trips require reconciliation');
  if(candidates.isEmpty)return null;
  final selected=candidates.values.single;
  if(!current())throw StateError('Session changed');
  final actual=await api.getTrip(id:selected.id);
  validate(actual);
  if(!current()||actual.id!=selected.id||actual.version<selected.version||actual.quote.id!=selected.quote.id)
    throw const FormatException('Invalid recovered trip');
  return actual;
}

/// The already confirmed zero-fee cancellation, not a new authorization.
/// Store the exact quote, fare identity and command key; never a token/code.
final class PendingCancellation {
  PendingCancellation(this.quote,this.fareQuoteId,this.key) {
    if (!quote.canCancel || quote.tripVersion<1 || quote.fee.currency!='YER' ||
        quote.currency!='YER' || quote.fee.minorUnits!=0 ||
        !RegExp(r'^[!-~]{16,128}$').hasMatch(key) ||
        !RegExp(r'^[0-9a-fA-F-]{36}$').hasMatch(fareQuoteId)) {
      throw const FormatException('Invalid cancellation journal');
    }
  }
  final CancellationQuote quote;
  final String fareQuoteId,key;
  Map<String,dynamic> toJson()=>{'quote':quote.toJson(),'fareQuoteId':fareQuoteId,'key':key};
  factory PendingCancellation.fromJson(Map<String,dynamic> json)=>PendingCancellation(
    CancellationQuote.fromJson(json['quote'] as Map<String,dynamic>),
    json['fareQuoteId'] as String,json['key'] as String);
}

abstract interface class CancellationJournal {
  Future<PendingCancellation?> read(String actor);
  Future<void> write(String actor,PendingCancellation value);
  Future<void> clear(String actor);
}

final class SecureCancellationJournal implements CancellationJournal {
  SecureCancellationJournal(Uri server):_namespace=Uri.encodeComponent(server.toString());
  final String _namespace;
  final _storage=const FlutterSecureStorage(aOptions:AndroidOptions(encryptedSharedPreferences:true));
  String _key(String actor) {
    if(!RegExp(r'^[0-9a-fA-F-]{36}$').hasMatch(actor))throw const FormatException('Invalid actor');
    return 'nuqla.cancellation.rider.$_namespace.$actor';
  }
  @override
  Future<PendingCancellation?> read(String actor) async {
    final value=await _storage.read(key:_key(actor));
    return value==null?null:PendingCancellation.fromJson(jsonDecode(value) as Map<String,dynamic>);
  }
  @override
  Future<void> write(String actor,PendingCancellation value)=>_storage.write(key:_key(actor),value:jsonEncode(value.toJson()));
  @override
  Future<void> clear(String actor)=>_storage.delete(key:_key(actor));
}

/// Captain cash attestation has no secret input. Freeze its exact version
/// and expected amount before transmission, independently of trip recovery.
final class PendingCashConfirmation {
  PendingCashConfirmation(this.tripId,this.fareQuoteId,this.version,this.minorUnits,this.key) {
    final uuid=RegExp(r'^[0-9a-fA-F-]{36}$');
    if(!uuid.hasMatch(tripId)||!uuid.hasMatch(fareQuoteId)||version<1||
        minorUnits<0||!RegExp(r'^[!-~]{16,128}$').hasMatch(key)) {
      throw const FormatException('Invalid cash confirmation journal');
    }
  }
  final String tripId,fareQuoteId,key;
  final int version,minorUnits;
  Map<String,dynamic> toJson()=>{'tripId':tripId,'fareQuoteId':fareQuoteId,
    'version':version,'minorUnits':minorUnits,'key':key};
  factory PendingCashConfirmation.fromJson(Map<String,dynamic> json)=>PendingCashConfirmation(
    json['tripId'] as String,json['fareQuoteId'] as String,json['version'] as int,
    json['minorUnits'] as int,json['key'] as String);
}
abstract interface class CashConfirmationJournal {
  Future<PendingCashConfirmation?> read(String actor);
  Future<void> write(String actor,PendingCashConfirmation value);
  Future<void> clear(String actor);
}
final class SecureCashConfirmationJournal implements CashConfirmationJournal {
  SecureCashConfirmationJournal(Uri server):_namespace=Uri.encodeComponent(server.toString());
  final String _namespace;
  final _storage=const FlutterSecureStorage(aOptions:AndroidOptions(encryptedSharedPreferences:true));
  String _key(String actor) {
    if(!RegExp(r'^[0-9a-fA-F-]{36}$').hasMatch(actor))throw const FormatException('Invalid actor');
    return 'nuqla.cash.captain.$_namespace.$actor';
  }
  @override
  Future<PendingCashConfirmation?> read(String actor) async {
    final value=await _storage.read(key:_key(actor));
    return value==null?null:PendingCashConfirmation.fromJson(jsonDecode(value) as Map<String,dynamic>);
  }
  @override
  Future<void> write(String actor,PendingCashConfirmation value)=>_storage.write(key:_key(actor),value:jsonEncode(value.toJson()));
  @override
  Future<void> clear(String actor)=>_storage.delete(key:_key(actor));
}

/// Persist only the command identity and nonsecret inputs. In particular,
/// start-code digits are never persisted; a restarted client must reconcile
/// the trip revision or explicitly re-enter the original code.
final class PendingCaptainCommand {
  PendingCaptainCommand(this.kind,this.id,this.tripId,this.version,this.key,
      {this.fareQuoteId,this.reason}) {
    final uuid=RegExp(r'^[0-9a-fA-F-]{36}$');
    final offer=['accept','reject'].contains(kind);
    if(!['accept','reject','arrive','start','complete','noShow'].contains(kind)||
        !uuid.hasMatch(id)||!uuid.hasMatch(tripId)||version<1||
        !RegExp(r'^[!-~]{16,128}$').hasMatch(key)||
        (offer ? fareQuoteId!=null : id!=tripId||fareQuoteId==null||!uuid.hasMatch(fareQuoteId!))||
        (kind=='reject'? !['distance_too_far','unavailable','other'].contains(reason):reason!=null)) {
      throw const FormatException('Invalid captain command journal');
    }
  }
  final String kind,id,tripId,key;
  final int version;
  final String? fareQuoteId,reason;
  Map<String,dynamic> toJson()=>{'kind':kind,'id':id,'tripId':tripId,'version':version,'key':key,
    if(fareQuoteId!=null)'fareQuoteId':fareQuoteId,if(reason!=null)'reason':reason};
  factory PendingCaptainCommand.fromJson(Map<String,dynamic> json) {
    if(json.keys.any((key)=>!['kind','id','tripId','version','key','fareQuoteId','reason'].contains(key))) {
      throw const FormatException('Unknown captain command journal field');
    }
    return PendingCaptainCommand(json['kind'] as String,json['id'] as String,
      json['tripId'] as String,json['version'] as int,json['key'] as String,
      fareQuoteId:json['fareQuoteId'] as String?,reason:json['reason'] as String?);
  }
}

abstract interface class CaptainCommandJournal {
  Future<PendingCaptainCommand?> read(String actor);
  Future<void> write(String actor,PendingCaptainCommand value);
  Future<void> clear(String actor);
}
final class SecureCaptainCommandJournal implements CaptainCommandJournal {
  SecureCaptainCommandJournal(Uri server):_namespace=Uri.encodeComponent(server.toString());
  final String _namespace;
  final _storage=const FlutterSecureStorage(aOptions:AndroidOptions(encryptedSharedPreferences:true));
  String _key(String actor) {
    if(!RegExp(r'^[0-9a-fA-F-]{36}$').hasMatch(actor))throw const FormatException('Invalid actor');
    return 'nuqla.command.captain.$_namespace.$actor';
  }
  @override
  Future<PendingCaptainCommand?> read(String actor) async {
    final value=await _storage.read(key:_key(actor));
    return value==null?null:PendingCaptainCommand.fromJson(jsonDecode(value) as Map<String,dynamic>);
  }
  @override
  Future<void> write(String actor,PendingCaptainCommand value)=>_storage.write(key:_key(actor),value:jsonEncode(value.toJson()));
  @override
  Future<void> clear(String actor)=>_storage.delete(key:_key(actor));
}
