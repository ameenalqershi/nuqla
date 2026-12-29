import '../support/support_desk.dart';
import '../documents/private_files.dart';
import '../notifications/application/push_registration_controller.dart';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../authentication/data/api_session_repository.dart';
import '../authentication/data/secure_session_vault.dart';
import '../authentication/data/session_guard_client.dart';
import '../authentication/domain/session_vault.dart';
import '../maps/key_free_maps.dart';
import '../network/connection_watch.dart';
import '../network/last_answers.dart';
import '../network/timeout_client.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import '../device_location/google_trip_map.dart';
import '../device_location/captain_location_publisher.dart';
import '../device_location/rider_device_pickup.dart';
import '../reporting/application/reporting_controller.dart';
export '../device_location/rider_device_pickup.dart' show RiderPickupPolicy;
import '../trips/trip_recovery.dart';
export '../trips/trip_recovery.dart' show BookingJournal, PendingBooking, CancellationJournal, PendingCancellation, CashConfirmationJournal, PendingCashConfirmation, CaptainCommandJournal, PendingCaptainCommand;
export '../device_location/captain_location_publisher.dart' show DeviceLocationSource, BackgroundTripLocationSource, CaptainLocationPolicy;
import '../pricing/application/control_pricing_controller.dart';
import '../shared/reasons.dart';
export '../pricing/application/control_pricing_controller.dart' show ControlPricingScope;

/// Qualification-only configuration. The caller must provide a pickup
/// explicitly confirmed by the current rider via the actual location flow.
/// No production entry point supplies this configuration yet.
final class RiderFareQualification {
  const RiderFareQualification({
    required this.economyCategoryId, required this.taxiCategoryId,
    required this.familyCategoryId, required this.confirmedPickup,
    this.cancellationReasons = const {},
  });
  final String economyCategoryId, taxiCategoryId, familyCategoryId;
  final Future<Address?> Function(Session session) confirmedPickup;
  final Map<String,String> cancellationReasons;
}

final class AppDependencies {
  AppDependencies({required String role, Uri? baseUri, http.Client? transport, SessionVault? vault, this.enableReportingDashboard = const bool.fromEnvironment('NUQLA_REPORTS'), this.enableCashEarnings = const bool.fromEnvironment('NUQLA_CASH_EARNINGS'), RiderFareQualification? riderFareQualification, this.enableCashCycle = const bool.fromEnvironment('NUQLA_CASH_CYCLE'), ControlPricingScope? controlPricingScope, DeviceLocationSource? captainLocationSource, CaptainLocationPolicy? captainLocationPolicy, this.enableTripRecovery = const bool.fromEnvironment('NUQLA_TRIP_RECOVERY'), BookingJournal? bookingJournal, CancellationJournal? cancellationJournal, CashConfirmationJournal? cashConfirmationJournal, Duration? tripPollInterval, CaptainCommandJournal? captainCommandJournal, DeviceLocationSource? riderLocationSource, RiderPickupPolicy? riderPickupPolicy, this.enableTripTracking=const bool.fromEnvironment('NUQLA_TRIP_TRACKING'), this.enableGoogleTripMap=const bool.fromEnvironment('NUQLA_GOOGLE_TRIP_MAP'), TripMapBuilder? tripMapBuilder, this.enableGooglePickupMap=const bool.fromEnvironment('NUQLA_GOOGLE_PICKUP_MAP'), PickupMapBuilder? pickupMapBuilder, this.enableTripHistory=const bool.fromEnvironment('NUQLA_TRIP_HISTORY'), this.enableTripRatings=const bool.fromEnvironment('NUQLA_TRIP_RATINGS'), this.enableReportedNoShow=const bool.fromEnvironment('NUQLA_REPORTED_NO_SHOW'), this.enableControlTripRead=const bool.fromEnvironment('NUQLA_CONTROL_TRIP_READ'), this.enableControlReassignment=const bool.fromEnvironment('NUQLA_CONTROL_REASSIGNMENT'), Map<String,String>? reassignmentReasons, this.enableControlCancellation=const bool.fromEnvironment('NUQLA_CONTROL_CANCELLATION'), Map<String,String>? operatorCancellationReasons, this.enableControlCaptains=const bool.fromEnvironment('NUQLA_CONTROL_CAPTAINS'), Map<String,String>? documentKindLabels, this.enableDocumentReview=const bool.fromEnvironment('NUQLA_CONTROL_DOCUMENT_REVIEW'), this.enableCaptainDocuments=const bool.fromEnvironment('NUQLA_CAPTAIN_DOCUMENTS'), this.enableCaptainRegistration=const bool.fromEnvironment('NUQLA_CAPTAIN_REGISTRATION'), this.enableStaffAccess=const bool.fromEnvironment('NUQLA_CONTROL_STAFF'), this.enableSupport=const bool.fromEnvironment('NUQLA_SUPPORT'), this.dial, this.enableSafety=const bool.fromEnvironment('NUQLA_SAFETY'), this.enableAccountPrivacy=const bool.fromEnvironment('NUQLA_ACCOUNT_PRIVACY'), this.enableHomeward=const bool.fromEnvironment('NUQLA_CAPTAIN_HOMEWARD'), this.enableSystemMonitoring=const bool.fromEnvironment('NUQLA_CONTROL_SYSTEM'), this.enableDispatchRules=const bool.fromEnvironment('NUQLA_CONTROL_DISPATCH_RULES'), this.enableSettlements=const bool.fromEnvironment('NUQLA_SETTLEMENTS'),this.enablePromotions=const bool.fromEnvironment('NUQLA_PROMOTIONS'), this.enableZones=const bool.fromEnvironment('NUQLA_ZONES'), this.enableNotices = const bool.fromEnvironment('NUQLA_NOTICES'), this.enablePayments = const bool.fromEnvironment('NUQLA_PAYMENTS'), this.enableServiceSettings = const bool.fromEnvironment('NUQLA_SERVICE_SETTINGS'), this.enableRiskReviews = const bool.fromEnvironment('NUQLA_RISK_REVIEWS'), this.paymentPollInterval = const Duration(seconds: 3), this.enableControlRiders=const bool.fromEnvironment('NUQLA_CONTROL_RIDERS'), this.safetyAlertInterval=const Duration(seconds:30), this.openLink, this.saveFile, this.pdfPages, Map<String,String>? suspensionReasons, Map<String,String>? documentRejectionReasons, Set<String>? vehicleDocumentKinds, this.documentImages, this.pushTokens, this.documentScanInterval=const Duration(seconds:2), this.streetMap=const bool.fromEnvironment('NUQLA_STREET_MAP'), this.refreshInterval}) :
    controlPricingScope = controlPricingScope ?? ControlPricingScope.fromEnvironment() {
    final pollSeconds=const int.fromEnvironment('NUQLA_TRIP_POLL_SECONDS');
    final poll=tripPollInterval??(pollSeconds==0||role=='control'?null:Duration(seconds:pollSeconds));
    if(poll!=null && (poll<const Duration(seconds:5)||poll>const Duration(seconds:60)||
        !enableTripRecovery||!enableCashCycle||!['rider','captain'].contains(role))) {
      throw ArgumentError('Trip polling requires cash recovery and a bounded 5–60 second interval');
    }
    this.tripPollInterval=poll;
    if(enableControlTripRead&&role!='control')throw ArgumentError('Control trip reads require the control role');
    this.suspensionReasons=suspensionReasons??parseReasons(
        const String.fromEnvironment('NUQLA_SUSPENSION_REASONS'));
    if(this.suspensionReasons.isNotEmpty&&(!enableControlCaptains||!validReasons(this.suspensionReasons))) {
      throw ArgumentError('Captain suspension requires control captains and valid reasons');
    }
    this.reassignmentReasons=reassignmentReasons??parseReasons(
        const String.fromEnvironment('NUQLA_REASSIGNMENT_REASONS'));
    if(enableControlReassignment&&(!enableControlTripRead||
        !validReasons(this.reassignmentReasons))) {
      throw ArgumentError('Control reassignment requires control trip reads and configured reasons');
    }
    this.documentKindLabels=documentKindLabels??parseReasons(
        const String.fromEnvironment('NUQLA_DOCUMENT_KINDS'));
    if(enableControlCaptains&&!validReasons(this.documentKindLabels)) {
      throw ArgumentError('Control captains require configured document kind labels');
    }
    this.documentRejectionReasons=documentRejectionReasons??parseReasons(
        const String.fromEnvironment('NUQLA_DOCUMENT_REJECTION_REASONS'));
    this.vehicleDocumentKinds=vehicleDocumentKinds??const String.fromEnvironment('NUQLA_VEHICLE_DOCUMENT_KINDS')
        .split(',').map((k)=>k.trim()).where((k)=>k.isNotEmpty).toSet();
    if(enableDocumentReview&&(!enableControlCaptains||
        !validReasons(this.documentRejectionReasons))) {
      throw ArgumentError('Document review requires control captains and configured rejection reasons');
    }
    if(enableCaptainDocuments&&(role!='captain'||documentImages==null||
        !validReasons(this.documentKindLabels)||
        !this.documentKindLabels.keys.toSet().containsAll(this.vehicleDocumentKinds)||
        !validReasons(this.documentRejectionReasons))) {
      throw ArgumentError('Captain documents require an image source, document kinds and rejection reasons');
    }
    if(enableSupport&&role!='control'&&documentImages==null)throw ArgumentError('Support requires an image source');
    if(enableStaffAccess&&role!='control')throw ArgumentError('Staff access requires the control role');
    if(enableCaptainRegistration&&!enableCaptainDocuments)throw ArgumentError('Captain registration requires captain documents');
    this.operatorCancellationReasons=operatorCancellationReasons??parseReasons(
        const String.fromEnvironment('NUQLA_CONTROL_CANCELLATION_REASONS'));
    if(enableControlCancellation&&(!enableControlTripRead||
        !validReasons(this.operatorCancellationReasons))) {
      throw ArgumentError('Control cancellation requires control trip reads and configured reasons');
    }
    if(enableTripRatings&&(!enableCashCycle||!['rider','captain'].contains(role))) {
      throw ArgumentError('Trip ratings require the participant cash cycle');
    }
    if(enableTripHistory&&(!enableTripRecovery||!enableCashCycle||
        !['rider','captain'].contains(role))) {
      throw ArgumentError('Trip history requires the owned cash recovery composition');
    }

    this.tripMapBuilder=tripMapBuilder??(streetMap?streetTripMap:null);
    this.pickupMapBuilder=pickupMapBuilder??(streetMap?streetPickupMap:null);
    if(enableGoogleTripMap&&!enableTripTracking) {
      throw ArgumentError('Google trip maps require owned trip tracking');
    }

    if(enableTripTracking&&(poll==null||!enableTripRecovery||!enableCashCycle||
        !['rider','captain'].contains(role))) {
      throw ArgumentError('Live tracking requires the scoped trip recovery and polling composition');
    }

    final uri = baseUri ?? Uri.parse(const String.fromEnvironment('NUQLA_API_URL', defaultValue: 'http://localhost:3000'));
    final local = ['localhost', '127.0.0.1', '10.0.2.2'].contains(uri.host);
    if (uri.scheme != 'https' && !local) throw ArgumentError('The API must use HTTPS outside local development');
    late final ApiSessionRepository repository;
    _transport = SessionGuardClient(_answers = LastAnswers(connection = ConnectionWatch(TimeoutClient(transport ?? http.Client()))),
        (token) => repository.refused(token));
    _repository = repository = ApiSessionRepository(baseUri: uri, transport: _transport, role: role, vault: vault ?? SecureSessionVault(role));
    api = _repository.api; auth = AuthController(_repository);
    _reader = auth.session?.actorId; auth.addListener(_readerChanged);
    if(pushTokens!=null){
      if(!const {'rider','captain'}.contains(role))throw ArgumentError('Push requires a rider or captain');
      _push=PushRegistrationController(auth,sessionApi,pushTokens!);
    }
    this.riderFareQualification=riderFareQualification;
    if(role=='rider'&&enableCashCycle) {
      final nativeEnabled=const bool.fromEnvironment('NUQLA_RIDER_GPS');
      if(riderLocationSource!=null||riderPickupPolicy!=null) {
        if(riderLocationSource==null||riderPickupPolicy==null||riderFareQualification==null)
          throw ArgumentError('Pickup source, policy and fare category configuration required');
        pickupSource=riderLocationSource;pickupPolicy=riderPickupPolicy;
      } else if(nativeEnabled&&!kIsWeb&&defaultTargetPlatform==TargetPlatform.android) {
        pickupSource=const AndroidRiderLocationSource();
        pickupPolicy=RiderPickupPolicy(
          maximumAge:const Duration(seconds:int.fromEnvironment('NUQLA_RIDER_GPS_MAX_AGE_SECONDS')),
          confirmationLifetime:const Duration(seconds:int.fromEnvironment('NUQLA_RIDER_PICKUP_LIFETIME_SECONDS')),
          maximumAccuracyMeters:(const int.fromEnvironment('NUQLA_RIDER_GPS_MAX_ACCURACY_METERS')).toDouble(),
          maximumSnapMeters:(const int.fromEnvironment('NUQLA_RIDER_PICKUP_MAX_SNAP_METERS')).toDouble());
        this.riderFareQualification??=RiderFareQualification(
          economyCategoryId:const String.fromEnvironment('NUQLA_ECONOMY_CATEGORY_ID'),
          taxiCategoryId:const String.fromEnvironment('NUQLA_TAXI_CATEGORY_ID'),
          familyCategoryId:const String.fromEnvironment('NUQLA_FAMILY_CATEGORY_ID'),
          confirmedPickup:(_)async=>null,
          cancellationReasons:parseReasons(
              const String.fromEnvironment('NUQLA_RIDER_CANCELLATION_REASONS')));
      }
    }

    if(enableTripRecovery && enableCashCycle && role=='rider') {
      this.bookingJournal=bookingJournal??SecureBookingJournal(uri);
      this.cancellationJournal=cancellationJournal??SecureCancellationJournal(uri);
    }

    if(enableTripRecovery && enableCashCycle && role=='captain') {
      this.cashConfirmationJournal=cashConfirmationJournal??SecureCashConfirmationJournal(uri);
      this.captainCommandJournal=captainCommandJournal??SecureCaptainCommandJournal(uri);
    }

    if (role == 'captain' && enableCashCycle) {
      final enabled = const bool.fromEnvironment('NUQLA_CAPTAIN_GPS');
      if (captainLocationSource != null || captainLocationPolicy != null) {
        if (captainLocationSource == null || captainLocationPolicy == null) throw ArgumentError('GPS source and policy must be provided together');
        locationSource=captainLocationSource; locationPolicy=captainLocationPolicy;
      } else if (enabled && !kIsWeb && defaultTargetPlatform==TargetPlatform.android) {
        locationSource=const AndroidDeviceLocationSource();
        locationPolicy=CaptainLocationPolicy(
          interval:const Duration(seconds:int.fromEnvironment('NUQLA_GPS_INTERVAL_SECONDS')),
          maximumAge:const Duration(seconds:int.fromEnvironment('NUQLA_GPS_MAX_AGE_SECONDS')),
          maximumAccuracyMeters:(const int.fromEnvironment('NUQLA_GPS_MAX_ACCURACY_METERS')).toDouble(),
          allowBackgroundTripTracking:const bool.fromEnvironment('NUQLA_CAPTAIN_BACKGROUND_GPS'));
      }
    }
    if(enableGooglePickupMap&&(role!='rider'||pickupSource==null||!enableGoogleTripMap)) {
      throw ArgumentError('Google pickup map requires the rider device and tracking composition');
    }
    if(enableReportedNoShow&&(role!='captain'||!enableCashCycle||!enableTripRecovery||locationSource==null||locationPolicy==null)) {
      throw ArgumentError('Reported no-show requires captain recovery and GPS');
    }
    if(locationPolicy?.allowBackgroundTripTracking==true&&
        (!enableTripRecovery||locationSource is! BackgroundTripLocationSource)) {
      throw ArgumentError('Background trip GPS requires recovery and a native service source');
    }

  }
  /// Explicit qualification switch. Production entry points do not enable it.
  final bool enableReportingDashboard;
  final bool enableCashEarnings;
  final bool enableCashCycle;
  final bool enableTripRecovery;
  final bool enableTripTracking;
  final bool enableTripHistory;
  final bool enableTripRatings;
  final bool enableReportedNoShow;
  final bool enableControlTripRead;
  final bool enableControlReassignment;
  late final Map<String,String> reassignmentReasons;
  /// Empty turns captain suspension off.
  late final Map<String,String> suspensionReasons;
  final bool enableControlCancellation;
  final bool enableControlCaptains;
  final bool enableDocumentReview;
  final bool enableCaptainDocuments;
  final bool enableCaptainRegistration;
  final bool enableStaffAccess;
  final bool enableSupport;
  /// Opens the phone's dialler with the number filled in; null only shows it.
  final Future<bool> Function(String phone)? dial;
  /// Opens another app, such as WhatsApp or the map, with a prepared link.
  final Future<bool> Function(Uri link)? openLink;
  /// Hands a finished file to the phone, where the person saves or shares it.
  final Future<bool> Function(String name, String contentType, Uint8List bytes)? saveFile;
  /// Draws the pages of a PDF file inside the app; null leaves the file to the phone.
  final Widget Function(Uint8List bytes)? pdfPages;
  /// Exported reports are read from this server only, and only over HTTPS.
  ReportArtifactTransport? reportFiles() => api.baseUri.scheme != 'https' ? null
      : ReportArtifactTransport(origin: Uri.parse(api.baseUri.origin), transport: _transport);
  final bool enableControlRiders;
  final bool enableHomeward;
  final bool enableSettlements;
  final bool enablePromotions;
  final bool enableZones;
  final bool enableNotices;
  final bool enablePayments;
  final bool enableServiceSettings;
  final bool enableRiskReviews;
  final Duration paymentPollInterval;
  final bool enableSystemMonitoring;
  final bool enableDispatchRules;
  final bool enableAccountPrivacy;
  final bool enableSafety;
  /// How often the control app asks for new safety reports while it is open.
  final Duration safetyAlertInterval;
  SupportDesk supportDesk()=>SupportDesk(auth:auth,api:api,sessionChanges:sessionChanges,baseUri:api.baseUri,transport:_transport,
      client:sessionApi,files:privateFiles,scanInterval:documentScanInterval,accessToken:_tokenFor);
  late final Map<String,String> documentRejectionReasons;
  late final Set<String> vehicleDocumentKinds;
  /// Returns the chosen photo, or null when the user backs out.
  final Future<Uint8List?> Function({required bool camera})? documentImages;
  final Duration documentScanInterval;
  /// How often an open screen reads again what other people may have changed; null leaves it as it was opened.
  final Duration? refreshInterval;
  static const everydayRefresh=Duration(seconds:20);
  final PushTokenSource? pushTokens;
  PushRegistrationController? _push;
  late final PrivateFileTransfer privateFiles=PrivateFileTransfer(_transport);
  late final Map<String,String> documentKindLabels;
  late final Map<String,String> operatorCancellationReasons;
  final bool enableGoogleTripMap;
  /// Streets drawn by the app itself, for when there is no map key.
  final bool streetMap;
  late final TripMapBuilder? tripMapBuilder;
  final bool enableGooglePickupMap;
  late final PickupMapBuilder? pickupMapBuilder;
  late final Duration? tripPollInterval;
  BookingJournal? bookingJournal;
  CancellationJournal? cancellationJournal;
  CashConfirmationJournal? cashConfirmationJournal;
  CaptainCommandJournal? captainCommandJournal;
  DeviceLocationSource? locationSource;
  CaptainLocationPolicy? locationPolicy;
  RiderFareQualification? riderFareQualification;
  DeviceLocationSource? pickupSource;
  RiderPickupPolicy? pickupPolicy;
  final ControlPricingScope? controlPricingScope;
  // Bound to one signed-in account; the token itself is the current one, renewed before it expires.
  NuqlaClient sessionApi(Session session) => NuqlaClient(baseUri:api.baseUri,transport:_transport,
      accessToken:() => _tokenFor(session));
  // Never rotate into another account while uploading a captured observation.
  Future<void> sendCaptainLocation(Session session,LocationUpdate fix) =>
      NuqlaClient(baseUri:api.baseUri,transport:_transport,
          accessToken:() => _tokenFor(session)).updateLocation(body:fix);
  Future<String?> _tokenFor(Session session) async {
    if (auth.busy || !identical(auth.session,session)) return null;
    final token = await _repository.accessToken();
    return !auth.busy && identical(auth.session,session) ? token : null;
  }
  /// Asks for the rights the server holds now; a failure waits for the next renewal.
  Future<void> renewSession() => _repository.renew().then((_) {}, onError: (_) {});
  Stream<Session?> get sessionChanges => _repository.changes;
  late final http.Client _transport;
  late final LastAnswers _answers;
  String? _reader;
  void _readerChanged() {
    if (_reader == auth.session?.actorId) return;
    _reader = auth.session?.actorId;
    _answers.forget();
  }
  late final ConnectionWatch connection;
  late final ApiSessionRepository _repository;
  late final NuqlaClient api;
  late final AuthController auth;
  void dispose() { _push?.dispose(); auth.dispose(); _repository.dispose(); _transport.close(); }
}
