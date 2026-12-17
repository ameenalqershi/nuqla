import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../profiles/application/profile_controller.dart';
import '../profiles/data/profile_repository.dart';
import '../places/application/places_controller.dart';
import '../places/data/api_places_repository.dart';
import '../geography/application/location_search_controller.dart';
import '../geography/application/trip_tracking_controller.dart';
import '../geography/application/zone_desk.dart';
import '../geography/zone_screens.dart';
import '../support/notice_composer.dart';
import '../shared/error_message.dart';
import '../reporting/application/reporting_controller.dart';
import '../reporting/report_screens.dart';
import '../pricing/application/fare_options_controller.dart';
import '../pricing/application/control_pricing_controller.dart';
import '../pricing/application/pricing_edit_controller.dart';
import '../shared/change_confirmation.dart';
import '../shared/proposal_controller.dart';
import '../fleet/application/category_edit_controller.dart';
import '../fleet/application/vehicle_category_controller.dart';
import '../notifications/application/notice_inbox_controller.dart';
import '../notifications/presentation/notice_inbox_slots.dart';
import '../pricing/presentation/rider_fare_slots.dart';
import 'app_dependencies.dart';
import '../wallets/wallet_read_controller.dart';
import '../finance/cash_earnings_controller.dart';
import '../finance/captain_insight.dart';
import '../finance/expense_desk.dart';
import '../finance/expense_screens.dart';
import '../finance/settlement_desk.dart';
import '../finance/settlement_screens.dart';
import '../trips/rider_cash_booking_controller.dart';
import '../trips/trip_history_controller.dart';
import '../trips/trip_rating_controller.dart';
import '../captains/captain_documents_controller.dart';
import '../captains/captain_joining_controller.dart';
import '../staff/audit_log_controller.dart';
import '../support/support_desk.dart';
import '../support/ticket_conversation.dart';
import '../staff/staff_access_controller.dart';
import '../staff/staff_sheets.dart';
import '../captains/captain_account_controller.dart';
import '../dispatch/dispatch_rules_controller.dart';
import '../profiles/account_privacy.dart';
import '../promotions/promotion_desk.dart';
import '../promotions/promotion_screens.dart';
import '../riders/control_list_screens.dart';
import '../staff/system_screens.dart';
import '../riders/list_filter.dart';
import '../riders/rider_directory.dart';
import '../captains/fleet_summary_controller.dart';
import '../safety/safety_desk.dart';
import '../safety/safety_screens.dart';
import '../captains/control_captains_controller.dart';
import '../captains/document_review_controller.dart';
import '../captains/private_files.dart';
import '../trips/operator_cancellation_controller.dart';
import '../trips/trip_recovery.dart' show tripDue;
import '../administration/risk_reviews.dart';
import '../administration/service_settings.dart';
import '../payments/money_desk.dart';
import '../payments/payment_control.dart';
import '../payments/payment_screens.dart';
import '../fleet/application/captain_duty_controller.dart';
import '../dispatch/captain_dispatch_controller.dart';
import '../dispatch/trip_reassignment_controller.dart';
import '../device_location/captain_location_publisher.dart';
import '../device_location/rider_device_pickup.dart';
import '../device_location/google_trip_map.dart';

/// Binds existing Figma-generated screens to actual use cases. The generated
/// geometry and the preview navigation registry remain the source of truth.
final class OriginalDesignRuntime extends DesignRuntime with WidgetsBindingObserver {
  OriginalDesignRuntime(this.role, this.dependencies) {
    _actor = auth.session?.actorId;
    profile = ProfileController(ProfileRepository(dependencies.api));
    if (dependencies.enableSystemMonitoring && role == 'control') _system = SystemController(auth, dependencies.sessionApi)..addListener(_changed);
    if (dependencies.enableDispatchRules && role == 'control') _rules = DispatchRulesController(auth, dependencies.sessionApi)..addListener(_changed);
    if (dependencies.enableAccountPrivacy && role != 'control') _privacy = AccountPrivacy(auth, dependencies.sessionApi)..addListener(_changed);
    if (dependencies.enableSettlements && role != 'rider') {
      final desk = SettlementDesk(auth, dependencies.sessionApi)..addListener(_changed);
      _settlements = SettlementScreens(desk, SettlementHost(role: role, captain: () => _captains?.selected, notice: _notice, go: _go, here: _currentRoute, money: _money));
    }
    if (role == 'control') {
      final host = AdminHost(notice: _notice, go: _go, here: _currentRoute, money: _money, phone: _normalizePhone);
      if (dependencies.enableServiceSettings) _serviceSettings = ServiceSettingsScreens(SettingsDesk(auth, dependencies.sessionApi)..addListener(_changed), host);
      if (dependencies.enableRiskReviews) _risk = RiskReviewScreens(RiskDesk(auth, dependencies.sessionApi)..addListener(_changed), host);
    }
    if (dependencies.enablePayments) {
      final host = PaymentHost(role: role, notice: _notice, go: _go, here: _currentRoute, money: _money, field: field, phone: _normalizePhone, interval: dependencies.paymentPollInterval,
        unpaid: _unpaidTrip, paid: _tippableTrip, tripPaid: _tripPaid,
        input: (key, original, {length, keyboard, hint, enabled = true}) => _input(key, original, length: length, keyboard: keyboard, hint: hint, enabled: enabled));
      switch (role) {
        case 'rider': _riderMoney = RiderPaymentScreens(RiderMoney(auth, dependencies.sessionApi)..addListener(_changed), host);
        case 'captain': _captainMoney = CaptainPaymentScreens(CaptainMoney(auth, dependencies.sessionApi)..addListener(_changed), host);
        default: _controlMoney = PaymentControlScreens(PaymentOperations(auth, dependencies.sessionApi)..addListener(_changed), host);
      }
    }
    if (dependencies.enableSettlements && role == 'captain') {
      final desk = ExpenseDesk(auth, dependencies.sessionApi)..addListener(_changed);
      _insight = CaptainInsight(auth, dependencies.sessionApi)..addListener(_changed);
      _expenses = ExpenseScreens(desk, ExpenseHost(notice: _notice, here: _currentRoute, field: field,
        input: (key, original, {length, keyboard, hint, enabled = true}) => _input(key, original, length: length, keyboard: keyboard, hint: hint, enabled: enabled)));
    }
    if (dependencies.enablePromotions) {
      final desk = PromotionDesk(auth, dependencies.sessionApi)..addListener(_changed);
      _promotions = PromotionScreens(desk, PromotionHost(role: role, notice: _notice, go: _go, here: _currentRoute, field: field, openLink: dependencies.openLink,
        input: (key, original, {length, keyboard, hint, enabled = true}) => _input(key, original, length: length, keyboard: keyboard, hint: hint, enabled: enabled)));
    }
    if (dependencies.enableNotices && role == 'control') {
      _notices = NoticeScreens(NoticeComposer(auth, dependencies.sessionApi)..addListener(_changed), NoticeHost(notice: _notice, go: _go, here: _currentRoute, field: field,
        input: (key, original, {length, hint, enabled = true}) => _input(key, original, length: length, hint: hint, enabled: enabled)));
    }
    if (dependencies.enableZones && role != 'rider') {
      final desk = ZoneDesk(auth, dependencies.sessionApi)..addListener(_changed), edit = ZoneEditController(auth, dependencies.sessionApi)..addListener(_changed);
      _zones = ZoneScreens(desk, edit, ZoneHost(role: role, openPrices: role == 'control' && dependencies.controlPricingScope != null ? _openZonePrices : null, notice: _notice, go: _go, here: _currentRoute, field: field, openLink: dependencies.openLink,
        input: (key, original, {length, keyboard, hint, enabled = true}) => _input(key, original, length: length, keyboard: keyboard, hint: hint, enabled: enabled)));
    }
    places = PlacesController(ApiPlacesRepository(dependencies.api));
    final fareConfig = role == 'rider' ? dependencies.riderFareQualification : null;
    locations = LocationSearchController(dependencies.api, auth: fareConfig == null ? null : auth);
    if (fareConfig != null) {
      final controller = FareOptionsController(dependencies.api, auth: auth);
      _fareSlots = RiderFareSlots(controller,
        economyCategoryId: fareConfig.economyCategoryId,
        taxiCategoryId: fareConfig.taxiCategoryId,
        familyCategoryId: fareConfig.familyCategoryId);
      _fareSession = auth.session;
      controller.addListener(_changed);
      auth.addListener(_syncFareSession);
    }
    if(role=='rider'&&fareConfig!=null&&dependencies.pickupSource!=null&&dependencies.pickupPolicy!=null) {
      _devicePickup=RiderDevicePickup(auth,dependencies.sessionApi,
          dependencies.pickupSource!,dependencies.pickupPolicy!);
      _devicePickup!.addListener(_changed);
    }
    if (role == 'rider' && dependencies.enableCashCycle && (fareConfig != null || dependencies.enableTripRecovery)) {
      _cashBooking = RiderCashBookingController(dependencies.api, auth, journal:dependencies.bookingJournal, cancellationJournal:dependencies.cancellationJournal,
        scopedApi:dependencies.enableTripRecovery?dependencies.sessionApi:null);
      _cashBooking!.addListener(_changed);
    }
    if (role == 'captain' && dependencies.enableCashCycle) {
      _duty = CaptainDutyController(dependencies.api, auth);
      _duty!.addListener(_changed);
      _dispatch = CaptainDispatchController(dependencies.api,auth,
        scopedApi:dependencies.enableTripRecovery?dependencies.sessionApi:null,
        cashJournal:dependencies.cashConfirmationJournal,commandJournal:dependencies.captainCommandJournal);
      _dispatch!.addListener(_changed);
      _dispatch!.addListener(_watchTripMoney);
      final source=dependencies.locationSource, policy=dependencies.locationPolicy;
      if (source!=null && policy!=null) {
        _gps=CaptainLocationPublisher(dependencies.sendCaptainLocation,auth,source,policy,
          verifyMeteredTrip:(session,id)async {
            final trip=await dependencies.sessionApi(session).getTrip(id:id);
            return trip.id==id&&trip.captainId==session.actorId&&trip.status=='inProgress';
          });
        _gps!.addListener(_changed);
      }

    }
    if (role == 'control') {
      _controlPricing = ControlPricingController(dependencies.api, auth, dependencies.controlPricingScope);
      _controlPricing!.addListener(_changed);
      _pricingEdit = PricingEditController(auth, dependencies.sessionApi)..addListener(_changed);
      _categoryEdit = CategoryEditController(auth, dependencies.sessionApi)..addListener(_changed);
      _fleetSummary = FleetSummaryController(auth, dependencies.sessionApi)..addListener(_changed);
    }
    if (role == 'control' && dependencies.enableReportingDashboard) {
      _reportSession = auth.busy ? null : auth.session;
      _reporting = ReportingController(dependencies.api,
        initialSession: _reportSession, sessionChanges: dependencies.sessionChanges, artifactTransport: dependencies.reportFiles());
      _reporting!.addListener(_changed);
      auth.addListener(_syncReportSession);
    }
    if (role == 'captain' && dependencies.enableCashEarnings) {
      _cashEarnings = CashEarningsController(dependencies.api, auth);
      _cashEarnings!.addListener(_changed);
    }
    if (role == 'rider' || role == 'captain') {
      _wallet = WalletReadController(dependencies.api, auth, role);
      _wallet!.addListener(_changed);
      _inbox = NoticeInboxController(dependencies.api, sessionChanges: dependencies.sessionChanges);
      _inboxSlots = NoticeInboxSlots(_inbox!, role: role);
      _inbox!.suspendSession();
      _inbox!.addListener(_changed);
    } else if (role == 'control') {
      _categories = VehicleCategoryController(dependencies.api, sessionChanges: dependencies.sessionChanges);
      _categories!.suspendSession();
      _categories!.addListener(_changed);
    }
    if(dependencies.enableTripRatings&&['rider','captain'].contains(role)) {
      _ratings=TripRatingController(auth,dependencies.sessionApi,role);
      _ratings!.addListener(_changed);
    }
    if(dependencies.enableControlCaptains&&role=='control') {
      _captains=ControlCaptainsController(auth,dependencies.sessionApi);
      _captains!.addListener(_changed);
      if(dependencies.suspensionReasons.isNotEmpty){
        _account=CaptainAccountController(auth,dependencies.sessionApi,dependencies.suspensionReasons);
        _account!.addListener(_changed);
      }
      if(dependencies.enableDocumentReview) {
        _review=DocumentReviewController(auth,dependencies.sessionApi,dependencies.privateFiles,
            dependencies.documentRejectionReasons);
        _review!.addListener(_changed);
      }
    }
    if(dependencies.enableCaptainDocuments&&role=='captain') {
      _ownDocuments=CaptainDocumentsController(auth,dependencies.sessionApi,dependencies.privateFiles,
          dependencies.documentKindLabels,dependencies.vehicleDocumentKinds,
          scanInterval:dependencies.documentScanInterval);
      _ownDocuments!.addListener(_changed);
    }
    if (role == 'control' && (dependencies.enableControlRiders || dependencies.enableControlTripRead || dependencies.enableControlCaptains)) {
      if (dependencies.enableControlRiders) _riders = RiderDirectory(auth, dependencies.sessionApi)..addListener(_changed);
      _lists = ControlListScreens(_riders, ControlListHost(api: () => auth.session == null ? null : dependencies.sessionApi(auth.session!),
        trips: () => _controlTrips, captains: () => _captains, account: () => _account, support: () => _support,
        accountNotes: () => field('control-account-notes'), notice: _notice, go: _go, here: _currentRoute), _changed);
    }
    if (dependencies.enableSafety) {
      final desk = _safety = SafetyDesk(auth, dependencies.sessionApi, alertInterval: role == 'control' ? dependencies.safetyAlertInterval : null)..addListener(_changed);
      if (role == 'control') desk.onAlert = _safetyAlert;
      _safetyScreens = SafetyScreens(desk, SafetyHost(role: role, trip: () => role == 'control' ? _controlTrips?.selected : _trackingTrip, trustedPhone: () => profile.profile?.emergencyPhone,
        notice: _notice, go: _go, here: _currentRoute, notes: () => field('safety-notes'), dial: dependencies.dial, openLink: dependencies.openLink,
        callSupport: (c) async { if (_support != null) { await _supportContact(c); } else { _notice(c, 'رقم الدعم غير متاح الآن'); } }));
    }
    if(dependencies.enableSupport) {
      _support=dependencies.supportDesk();
      _support!.addListener(_changed);
    }
    if(dependencies.enableStaffAccess&&role=='control') {
      _staff=StaffAccessController(auth,dependencies.sessionApi);
      _staff!.addListener(_changed);
      _audit=AuditLogController(auth,dependencies.sessionApi);
      _audit!.addListener(_changed);
    }
    if(dependencies.enableCaptainRegistration&&role=='captain') {
      _joining=CaptainJoiningController(auth,dependencies.sessionApi,dependencies.privateFiles,
          scanInterval:dependencies.documentScanInterval);
      _joining!.addListener(_changed);
    }
    if(dependencies.enableControlTripRead&&role=='control') {
      _controlTrips=TripHistoryController(auth,dependencies.sessionApi,role);
      _controlTrips!.addListener(_changed);
      if(dependencies.enableControlReassignment) {
        _reassign=TripReassignmentController(auth,dependencies.sessionApi,dependencies.reassignmentReasons);
        _reassign!.addListener(_changed);
      }
      if(dependencies.enableControlCancellation) {
        _operatorCancel=OperatorCancellationController(auth,dependencies.sessionApi,dependencies.operatorCancellationReasons);
        _operatorCancel!.addListener(_changed);
      }
    }
    if(dependencies.enableTripHistory&&['rider','captain'].contains(role)) {
      _history=TripHistoryController(auth,dependencies.sessionApi,role);
      _history!.addListener(_changed);
    }
    auth.addListener(_syncReadSessions);
    _syncReadSessions();
    for (final c in [auth, profile, places, locations]) {
      c.addListener(_changed);
    }
    if(dependencies.tripPollInterval!=null) {
      WidgetsBinding.instance.addObserver(this);
      final state=WidgetsBinding.instance.lifecycleState;
      _pollForeground=state==null||state==AppLifecycleState.resumed;
    }
  }
  SettlementScreens? _settlements;
  RiderPaymentScreens? _riderMoney;
  CaptainPaymentScreens? _captainMoney;
  PaymentControlScreens? _controlMoney;
  ServiceSettingsScreens? _serviceSettings;
  RiskReviewScreens? _risk;
  Trip? get _finishedTrip {
    final trip = _historyViewing ? _history?.selected : _cashBooking?.trip;
    return trip?.status == 'completed' && trip?.finalFare != null ? trip : null;
  }
  UnpaidTrip? _unpaidTrip() {
    final trip = _finishedTrip;
    return trip == null || trip.paymentStatus != 'pending' ? null : (id: trip.id, due: tripDue(trip));
  }
  UnpaidTrip? _tippableTrip() {
    final trip = _finishedTrip, receipt = _historyViewing ? _history?.receipt : _cashBooking?.receipt;
    return trip == null || receipt == null || receipt.tip.minorUnits > 0 || trip.paymentMethod.kind == 'cash' || trip.paymentStatus != 'succeeded' ? null : (id: trip.id, due: tripDue(trip));
  }
  Future<void> _tripPaid() async {
    if (_historyViewing) { if (await _history!.refreshSelected()) await _history!.loadReceipt(); }
    else if (await _cashBooking?.refresh() == true) { await _cashBooking!.loadReceipt(); }
  }
  PromotionScreens? _promotions;
  ZoneScreens? _zones;
  NoticeScreens? _notices;
  ExpenseScreens? _expenses;
  CaptainInsight? _insight;
  String? get _endedTrip => _dispatch?.trip?.status == 'completed' ? _dispatch!.trip!.id : null;
  void _watchTripMoney() { if (!_historyViewing) _insight?.loadTrip(_endedTrip); }
  final String role;
  final AppDependencies dependencies;
  AuthController get auth => dependencies.auth;
  late final ProfileController profile;
  late final PlacesController places;
  late final LocationSearchController locations;
  RiderFareSlots? _fareSlots;
  RiderDevicePickup? _devicePickup;
  Address? _pickupDestination;
  Session? _pickupSession;
  GeoPoint? _pickupAnchor;
  int _pickupMapEpoch=0;
  bool _pickupMoving=false;
  void _clearPickupMap() {
    ++_pickupMapEpoch;_pickupAnchor=null;_pickupMoving=false;
  }

  Future<void> _capturePickup(BuildContext c)async {
    final device=_devicePickup,session=_pickupSession,generation=_pickupMapEpoch;
    if(device==null||session==null||!identical(session,auth.session)||_pickupMoving)return;
    await device.capture();
    if(!_currentRoute(c)||generation!=_pickupMapEpoch||
        !identical(session,auth.session)||!identical(session,_pickupSession)||_pickupMoving)return;
    // A real destination is an initial camera anchor only. It cannot
    // become pickup without a deliberate map selection and confirmation.
    if(dependencies.enableGooglePickupMap)_pickupAnchor??=device.candidate?.point??_pickupDestination?.point;
    notifyListeners();
  }

  Widget _pickupMapSlot(BuildContext c,Container original) {
    if(!dependencies.enableGooglePickupMap)return original;
    final session=_pickupSession,anchor=_pickupAnchor,device=_devicePickup,generation=_pickupMapEpoch;
    bool current()=>_currentRoute(c)&&_pollForeground&&session!=null&&
        identical(session,auth.session)&&identical(session,_pickupSession)&&
        generation==_pickupMapEpoch;
    Widget child=unavailableTripMap('حدد موقعك أو ابحث عن وجهة أولاً');
    if(current()&&anchor!=null&&device!=null&&TripMapFrame.validPoint(anchor)) {
      void moving(){
        if(!current())return;
        _pickupMoving=true;
        device.clear();
        notifyListeners();
      }
      void selected(GeoPoint point){
        if(!current()||!_pickupMoving||!TripMapFrame.validPoint(point))return;
        _pickupMoving=false;
        unawaited(device.resolveManual(point));
      }
      final candidate=device.candidate?.point;
      child=dependencies.pickupMapBuilder?.call(anchor,candidate,moving,selected)??
          GooglePickupMap(key:ValueKey(generation),anchor:anchor,candidate:candidate,
            moving:moving,selected:selected);
    }
    return SizedBox(width:original.constraints!.maxWidth,height:original.constraints!.maxHeight,child:child);
  }


  Future<void> _beginDevicePickup(BuildContext c,{Address? destination})async {
    final device=_devicePickup,session=auth.session;
    if(device==null||session==null||device.busy||!_currentRoute(c))return;
    if(dependencies.enableTripRecovery&&!await _recoverTrip(c))return;
    if(_cashBooking?.unresolved==true||_cashBooking?.cancellationUnresolved==true) {
      _notice(c,'تحقق من نتيجة الطلب السابق أولاً');return;
    }
    final trip=_cashBooking?.trip;
    if(trip!=null&&!['completed','cancelled','noShow'].contains(trip.status)) {
      final next=_riderTripScreen();if(next!=null)_go(c,next,replace:true);return;
    }
    if(!_currentRoute(c)||!identical(auth.session,session))return;
    device.clear();_clearFare();_clearPickupMap();
    _pickupDestination=destination;_pickupSession=session;
    _go(c,20);
  }

  String _pickupText(String key) {
    final device=_devicePickup,candidate=device?.candidate;
    if(key=='pickup-map')return 'خريطة غير حية';
    if(device==null)return key=='pickup-title'?'تحديد الموقع غير متاح':'—';
    return switch(key) {
      'pickup-title'=>candidate?.label??(device.busy?'جارٍ تحديد الموقع':'حدد موقع الانطلاق'),
      'pickup-detail'=>candidate==null?(_pickupMoving?'حرّك الخريطة لاختيار النقطة':device.error??(_pickupAnchor!=null?'حرّك الخريطة لاختيار النقطة':'تحقق من الموقع الدقيق')):
          '${candidate.point.latitude.toStringAsFixed(6)}, ${candidate.point.longitude.toStringAsFixed(6)}',
      'pickup-confirm'=>device.busy||_pickupMoving?'جارٍ التحقق':candidate==null?'إعادة المحاولة':'تأكيد الموقع',
      'pickup-settings-title'=>'خدمات الموقع',
      'pickup-settings-info'=>'تحقق من إذن الموقع الدقيق',
      'pickup-settings-action'=>'تحديد الموقع',
      _=>'—',
    };
  }

  Session? _fareSession;
  Address? _farePickup, _fareDestination;
  int _fareGeneration = 0;
  bool _fareLoading = false;
  FareOptionsController? get _fare => _fareSlots?.controller;

  void _clearFare() {
    ++_fareGeneration;
    _fareLoading = false;
    _farePickup = null;
    _fareDestination = null;
    _fare?.reset();
  }

  String _fareEta(int screen) {
    final eta = _fareSlots?.etaText(screen) ?? '—', desk = _promotions?.desk, quote = _fareSlots?.quoteForScreen(screen);
    if (desk?.code == null || quote == null || !desk!.checked(quote)) return eta;
    final discount = desk.discountFor(quote);
    return discount == null ? '$eta • الرمز لا ينطبق' : '$eta • بعد خصم ${plainNumber(discount.minorUnits, 2)}';
  }

  void _syncFareSession() {
    if (_disposed) return;
    final session = auth.busy ? null : auth.session;
    if (!identical(session, _fareSession)) {
      _fareSession = session;
      _pickupDestination=null;_pickupSession=null;_clearPickupMap();
      _clearFare();
    }
  }

  bool _fareCurrent(BuildContext c, int generation, Session session) =>
      !_disposed && c.mounted && ModalRoute.of(c)?.isCurrent == true &&
      generation == _fareGeneration && !auth.busy &&
      identical(auth.session, session);

  Future<void> _loadFare(BuildContext c, Address destination, {bool replace = false}) async {
    final controller = _fare;
    final session = auth.session;
    final config = dependencies.riderFareQualification;
    if (controller == null || config == null || session == null ||
        session.role != 'rider' || auth.busy || _fareLoading) return;
    if (dependencies.enableTripRecovery && !await _recoverTrip(c)) return;
    if (_cashBooking?.trip != null && !['completed','cancelled','noShow'].contains(_cashBooking!.trip!.status)) {
      final next=_riderTripScreen();
      if(next!=null)_go(c,next,replace:true);
      return;
    }
    if (_cashBooking?.unresolved == true) {
      _notice(c, 'تحقق من نتيجة الحجز السابق أولاً'); return;
    }
    _clearFare();
    final generation = _fareGeneration;
    _fareDestination = destination;
    _fareLoading = true;
    try {
      final pickup = _devicePickup!=null?_devicePickup!.confirmed(session):await config.confirmedPickup(session);
      if (!_fareCurrent(c, generation, session)) return;
      if (pickup == null || pickup.id == destination.id || pickup.point == destination.point) {
        if(_devicePickup!=null) {
          _fareLoading=false;
          await _beginDevicePickup(c,destination:destination);
        } else _notice(c, 'حدد نقطة انطلاق مختلفة أولاً');
        return;
      }
      _farePickup = pickup;
      _fareDestination = destination;
      await controller.load(FareRequest(pickup: pickup, destination: destination));
      if (!_fareCurrent(c, generation, session)) return;
      if (controller.error != null) {
        _notice(c, controller.error!);
        return;
      }
      final slots = _fareSlots!;
      if (slots.hasUnmappedOptions) {
        _notice(c, 'فئات الرحلات غير مهيأة');
        return;
      }
      final screen = slots.firstAvailableScreen;
      if (screen != null) {
        final desk = _promotions?.desk;
        if (desk?.code != null && !await desk!.price(controller.quotes) && _fareCurrent(c, generation, session)) {
          _notice(c, desk.error ?? 'تعذر التحقق من رمز الخصم. الأسعار دون خصم');
        }
        if (!_fareCurrent(c, generation, session)) return;
        _go(c, screen, replace: replace);
      } else if (slots.showNoVehicles) {
        _go(c, 42, replace: replace);
      } else {
        _notice(c, 'انتهت صلاحية العروض، أعد البحث');
      }
    } catch (e) {
      if (_fareCurrent(c, generation, session)) {
        controller.reset();
        _notice(c, errorMessage(e));
      }
    } finally {
      if (!_disposed && generation == _fareGeneration) {
        _fareLoading = false;
        notifyListeners();
      }
    }
  }

  RiderCashBookingController? _cashBooking;
  TripHistoryController? _history;
  bool _historyViewing=false;
  TripRatingController? _ratings;
  int get _ratingScreen=>role=='rider'?37:28;
  Trip? get _ratingCandidate=>_historyViewing?_history?.selected:_cashBooking?.trip;
  bool _openRating(BuildContext c,Trip? trip) {
    final ratings=_ratings;
    if(ratings==null||trip==null||!ratings.eligible(trip)||!_currentRoute(c))return false;
    if(ratings.trip?.id!=trip.id)field('rating-comment').clear();
    return ratings.open(trip);
  }
  Widget _stars(Text original) {
    final ratings=_ratings;
    if(ratings==null||ratings.trip==null)return _replacement(original,'☆☆☆☆☆');
    return Row(mainAxisAlignment:MainAxisAlignment.end,textDirection:TextDirection.ltr,
        children:[for(var n=1;n<=5;n++)
          Semantics(button:true,selected:ratings.score==n,label:'$n من 5',
            child:GestureDetector(key:ValueKey('rating-star-$n'),
              onTap:ratings.busy||ratings.locked?null:()=>ratings.choose(n),
              child:Text(n<=ratings.score?'★':'☆',style:original.style,
                textDirection:TextDirection.ltr,textHeightBehavior:original.textHeightBehavior)))]);
  }
  String _receivedText(String key) {
    final ratings=_ratings;
    final index=int.tryParse(key.split('-').last)??-1;
    final rows=ratings?.rows??const <ReceivedRating>[];
    if(index<0||index>=rows.length)return key.startsWith('received-score-')?'—':
        index==0?(ratings?.listBusy==true?'جارٍ التحميل':ratings?.listError??'لا توجد تقييمات'):'';
    final row=rows[index];
    return key.startsWith('received-score-')?'★'*row.score+'☆'*(5-row.score):
        row.comment??'بدون ملاحظات';
  }
  void _leaveRating(BuildContext c) {
    _ratings?.abandon();field('rating-comment').clear();
    if(role=='captain')Navigator.of(c).pushNamedAndRemoveUntil('/screen/1',(r)=>false);
    else if(Navigator.of(c).canPop())Navigator.of(c).pop();
    else _go(c,9,replace:true);
  }
  Future<void> _submitRating(BuildContext c)async{
    final ratings=_ratings;
    if(ratings==null||!ratings.canSubmit||!_currentRoute(c))return;
    final ok=await ratings.submit(_text('rating-comment'));
    if(!_currentRoute(c))return;
    if(ok){_notice(c,'تم إرسال التقييم');_leaveRating(c);}
    else _notice(c,ratings.error??'تعذر إرسال التقييم');
  }

  TripHistoryController? _controlTrips;
  int _controlEventOffset=0;
  static const _controlTripRows={
    'control-03-fig-19:2208':0,'control-03-fig-19:2210':1,
    'control-03-fig-19:2212':2,'control-03-fig-19:2214':3,'control-03-fig-19:2216':4,
  };
  Trip? _controlTripAt(int index){
    final rows=_controlTrips?.rows??const <Trip>[];
    return index>=0&&index<rows.length?rows[index]:null;
  }
  String _controlTripTitle(Trip trip)=>'${trip.referenceNumber} • ${_historyStatus(trip)}';
  String _eventStatus(String status)=>switch(status){
    'searching'=>'تم الحجز','assigned'=>'قبول الكابتن','arriving'=>'الكابتن في الطريق',
    'arrived'=>'الوصول للراكب','inProgress'=>'بدء الرحلة','completed'=>'إنهاء الرحلة',
    'cancelled'=>'إلغاء الرحلة','noShow'=>'بلاغ عدم حضور',_=>'حالة غير متاحة',
  };
  String _controlEventTime(DateTime value){
    final utc=value.toUtc().add(const Duration(hours:3));
    return '${utc.hour.toString().padLeft(2,'0')}:${utc.minute.toString().padLeft(2,'0')}';
  }
  String _controlTripText(String key){
    final h=_controlTrips,t=h?.selected;
    if(key=='control-trip-list-scope')return h?.canList==true?h!.filter.summary(tripStates,'ضمن صلاحياتك • كل الفترات'):'الرحلات غير متاحة';
    if(key=='control-trip-management-unavailable')return 'الإجراء غير متاح';
    if(key=='control-trip-cancel-state'){
      final x=_operatorCancel,q=x?.quoteFor(t);
      if(x?.eligible(t)!=true)return 'الإجراء غير متاح';
      if(q==null)return x!.busy?'جارٍ التحقق':'يتطلب سبباً';
      return '${x!.reasons[q.reasonCode]} • ${q.fee.minorUnits==0?'دون رسوم':'الرسوم ${_money(q.fee)}'}';
    }
    if(key=='control-trip-proceed'){
      final x=_operatorCancel;
      if(x?.quoteFor(t)==null)return 'متابعة الإجراء';
      return x!.busy?'جارٍ التحقق':x.unresolvedFor(t)?'إعادة المحاولة':'تأكيد الإلغاء';
    }
    if(key=='control-trip-reassign-state')return _reassign?.eligible(t)==true?'للطلبات المؤهلة':'الإجراء غير متاح';
    if(key.startsWith('control-trip-row-')||key.startsWith('control-trip-sub-')){
      final index=int.tryParse(key.split('-').last)??-1;
      final trip=_controlTripAt(index),title=key.startsWith('control-trip-row-');
      if(trip==null)return !title||index!=0?'':h?.busy==true?'جارٍ تحميل الرحلات':
          h?.error!=null?'تعذر تحميل الرحلات':h?.canList!=true?'الرحلات غير متاحة':'لا توجد رحلات';
      return title?_controlTripTitle(trip):'${trip.pickup.label} ← ${trip.destination.label}';
    }
    if(key.startsWith('control-trip-event-')){
      final index=(int.tryParse(key.split('-').last)??-1)+_controlEventOffset;
      final timeline=t?.timeline??const <TripStatusEvent>[];
      if(index<0||index>=timeline.length)return '';
      return key.startsWith('control-trip-event-time-')?_controlEventTime(timeline[index].occurredAt):
          timeline[index].eventKind=='assignment_released'?'تحرير الإسناد السابق':_eventStatus(timeline[index].status);
    }
    if(t==null)return key=='control-trip-reference'?'الرحلة غير متاحة':'—';
    return switch(key){
      'control-trip-reference'=>'الرحلة ${t.referenceNumber}',
      'control-trip-status'=>_historyStatus(t),
      'control-trip-rider'=>t.rider.displayName,
      'control-trip-captain'=>t.captain?.displayName??'لم يُسند كابتن',
      'control-trip-fare'=>t.finalFare==null?'تقديري • ${_money(t.quote.amount)}':'نهائي • ${_money(t.finalFare!)}',
      'control-trip-timeline-summary'=>t.timeline.isEmpty?'لا توجد أحداث':t.timeline.last.eventKind=='assignment_released'?'تحرير الإسناد السابق':_eventStatus(t.timeline.last.status),
      _=>'—',
    };
  }
  ControlCaptainsController? _captains;
  CaptainAccountController? _account;
  RiderDirectory? _riders;
  ControlListScreens? _lists;
  bool _suspendedList=false;
  String _accountText(String key){
    final x=_account,c=x?.target,rider=c?.role=='rider';
    final period=c==null?'—':x!.restoring?'فورًا':suspensionPeriods[x.period]?.$1??(x.period=='open'?'حتى إعادة التفعيل':'اختر المدة');
    return switch(key){
      'control-account-title'=>'${c!=null&&x!.restoring?'إعادة تفعيل حساب':'تعليق حساب'} ${rider?'العميل':'الكابتن'}',
      'control-account-role'=>rider?'العميل':'الكابتن',
      'control-account-captain'=>c?.name??'الحساب غير متاح',
      'control-account-reason'=>c==null?'—':x!.restoring?'اكتملت المراجعة':x.reasons[x.reason]??'اختر السبب',
      'control-account-period'||'control-confirm-amount'=>period,
      'control-confirm-operation'=>c==null?'لا يوجد إجراء للمراجعة':x!.busy?'جارٍ التنفيذ':'${x.restoring?'إعادة تفعيل':'تعليق حساب'} ${rider?'عميل':'كابتن'}',
      'control-confirm-reference'=>c?.name??'—',
      'control-confirm-amount-label'=>'المدة',
      'control-confirm-reason'=>c==null?'—':x!.restoring?'اكتملت المراجعة':x.reasons[x.reason]??'—',
      _=>'—',
    };
  }
  Future<bool> _activateAccount(BuildContext c,int screen,ScreenAction action)async{
    final x=_account!;
    final target=x.target;
    if(x.busy||target==null)return true;
    if(action.id=='control-39-reason'){
      final value=await chooseFrom(c,'سبب التعليق',[for(final e in x.reasons.entries)(e.key,e.value)]);
      if(value!=null)x.chooseReason(value);
      return true;
    }
    if(action.id=='control-39-period'){
      final value=await chooseFrom(c,'مدة التعليق',[for(final e in suspensionPeriods.entries)(e.key,e.value.$1),('open','حتى إعادة التفعيل')]);
      if(value!=null)x.choosePeriod(value);
      return true;
    }
    if(screen==39){
      if(!x.ready){_notice(c,'اختر السبب والمدة');return true;}
      x.review(_text('control-account-notes'));
      return false;
    }
    final result=await x.submit();
    if(!_currentRoute(c))return true;
    if(!result){_notice(c,x.error??'تعذر تنفيذ الإجراء');return true;}
    field('control-account-notes').clear();
    if(x.captain case final captain?)_captains?.replaceSelected(captain);
    if(target.role=='rider')unawaited(_riders?.open(target.id));
    final navigator=Navigator.of(c),origin=target.role=='rider'?10:7;
    navigator.popUntil((r)=>r.isFirst||r.settings.name=='/screen/$origin');
    unawaited(navigator.pushNamed('/screen/55'));
    return true;
  }
  static const _captainScreens=[6,7,8,67,68];
  static const _captainRows={
    'control-67-fig-32:2938':0,'control-67-fig-32:2940':1,'control-67-fig-32:2942':2,'control-67-fig-32:2944':3,
    'control-68-fig-32:2948':0,'control-68-fig-32:2950':1,'control-68-fig-32:2952':2,
  };
  Captain? _captainAt(int index){
    final rows=_captains?.rows??const <Captain>[];
    return index>=0&&index<rows.length?rows[index]:null;
  }
  static String _captainName(Captain c)=>c.fullName.trim().isEmpty?'كابتن دون اسم مسجل':c.fullName;
  static String _captainState(Captain c)=>switch(c.status){
    'pending'=>'بانتظار المراجعة','suspended'=>'موقوف','rejected'=>'مرفوض',
    _=>switch(c.availability){'online'=>'متاح','busy'=>'في رحلة','break'=>'استراحة',_=>'غير متصل'},
  };
  static String _captainRating(Captain c)=>c.rating?.toStringAsFixed(1)??'بدون تقييم';
  static String _documentState(Document d){
    final e=d.expiresAt?.toUtc().add(const Duration(hours:3));
    final until=e==null?'':' • حتى ${e.year}/${e.month.toString().padLeft(2,'0')}/${e.day.toString().padLeft(2,'0')}';
    return switch(d.status){
      'approved'=>'معتمدة$until','pending'=>'قيد المراجعة$until','expired'=>'منتهية الصلاحية',_=>'مرفوضة',
    };
  }
  String _captainsText(String key){
    final x=_captains,c=x?.selected;
    if(key=='control-captains-title')return x?.filtered==true?x!.applied.summary(captainStates,'كل الكباتن'):_suspendedList?'الحسابات الموقوفة':'الكباتن النشطون';
    if(key=='control-captain-unavailable-1'&&c!=null&&_account?.mayChange('captain')==true)return c.status=='suspended'?'إعادة تفعيل الحساب':'تعليق الحساب';
    final fleet=key.startsWith('control-captains-menu-')?_fleetSummary?.captains:null;
    if(fleet!=null){
      final text=switch(key){
        'control-captains-menu-active'=>'${fleet.availableCaptains} متاح الآن',
        'control-captains-menu-requests'=>'${fleet.pendingCaptains} بانتظار المراجعة',
        'control-captains-menu-unavailable-0'=>'${fleet.suspendedCaptains} موقوف',
        'control-captains-menu-unavailable-1'=>fleet.averageRating==null?'لا توجد تقييمات':'متوسط ${fleet.averageRating!.toStringAsFixed(2)}',
        _=>null,
      };
      if(text!=null)return text;
    }
    if(key=='control-captains-menu-unavailable-0'&&_account!=null&&x?.canList==true)return 'ضمن صلاحياتك';
    if(key.startsWith('control-captains-menu-')){
      return key.contains('unavailable')||x?.canList!=true?'غير متاح':'ضمن صلاحياتك';
    }
    if(key.startsWith('control-captain-row-')){
      final index=int.tryParse(key.split('-').last)??-1,row=_captainAt(index);
      if(row==null){
        if(index!=0||!key.contains('-title-'))return '';
        return x?.busy==true?'جارٍ تحميل الكباتن':x?.error!=null?'تعذر تحميل الكباتن':
            x?.canList!=true?'قائمة الكباتن غير متاحة':'لا توجد نتائج';
      }
      if(key.contains('-mark-'))return '•';
      if(key.contains('-title-'))return _captainName(row);
      return row.status=='approved'&&row.availability!='offline'?
          '${_captainState(row)} • ${_captainRating(row)}':_captainState(row);
    }
    if(key=='control-captain-document-images'){
      final r=_review,pending=(x?.documents??const <Document>[]).where((d)=>d.status=='pending');
      if(r==null)return 'عرض الملفات غير متاح بعد';
      if(r.busy)return 'جارٍ التنفيذ';
      if(!r.canOpen)return 'غير متاح';
      return pending.isEmpty?'لا توجد وثائق بانتظار القرار':
          pending.every(r.opened)?'فُتحت ملفات هذه الصفحة':'اضغط الوثيقة لعرض ملفها';
    }
    if(key.startsWith('control-captain-document-')){
      final index=int.tryParse(key.split('-').last)??-1,rows=x?.documents??const <Document>[];
      final title=key.contains('-title-');
      if(index<0||index>=rows.length){
        if(index!=0||!title)return '';
        return x?.busy==true?'جارٍ تحميل الوثائق':x?.error!=null?'تعذر تحميل الوثائق':
            c==null||x?.canReadDocuments!=true?'الوثائق غير متاحة':'لا توجد وثائق مرفوعة';
      }
      return title?dependencies.documentKindLabels[rows[index].kind]??rows[index].kind:_documentState(rows[index]);
    }
    if(key=='control-captain-unavailable-0'&&c!=null&&_settlements?.desk.canList==true)return 'كشف الحساب';
    if(key.startsWith('control-captain-unavailable-'))return 'غير متاح';
    if(c==null)return key=='control-captain-name'?'الكابتن غير متاح':'—';
    final v=c.vehicle;
    return switch(key){
      'control-captain-name'=>_captainName(c),
      'control-captain-state'=>_captainState(c),
      'control-captain-vehicle'=>v==null?'لا توجد مركبة مسجلة':'${v.make} ${v.model}',
      'control-captain-plate'=>v==null?'—':'لوحة ${v.plate} • ${v.color}',
      'control-captain-rating'=>_captainRating(c),
      'control-captain-documents'=>x?.canReadDocuments==true?'عرض حالة الوثائق':'غير متاح',
      _=>'—',
    };
  }
  DocumentReviewController? _review;
  SupportDesk? _support;
  String _supportText(String key){
    final x=_support;
    if(x==null)return key.endsWith('-0')||!key.contains('-row-')?'غير متاح':'';
    if(key.startsWith('support-row-')){
      final index=int.parse(key.split('-').last),size=role=='rider'?2:3,rows=x.window(size);
      if(index<rows.length){
        final t=rows[index];
        return role=='rider'?(key.contains('title')?t.subject:'${t.referenceNumber} • ${supportStatus(t)}'):
            key.contains('title')?'${t.referenceNumber} • ${supportStatus(t)}':'${t.subject} • ${t.requesterDisplayName??'العميل'}';
      }
      if(index!=0||!key.contains('title'))return '';
      return x.busy?'جارٍ التحميل':!x.may('listTickets')?'التذاكر غير متاحة':x.error!=null?'تعذر تحميل التذاكر':'لا توجد تذاكر';
    }
    final t=x.ticket;
    return switch(key){
      'support-subject'=>supportCategories[x.category]??'اختر الموضوع',
      'support-trip'=>x.tripLabel??'اختياري',
      'support-message'=>_text('support-message').isEmpty?'اضغط للكتابة':_text('support-message').replaceAll('\n',' '),
      'support-attachment'=>x.image==null?'إرفاق صورة (اختياري)':'صورة جاهزة للإرسال',
      'support-closed-title'=>x.closedList?'العودة إلى التذاكر الجارية':'التذاكر المغلقة',
      'support-closed-note'=>x.requester!=null?'تذاكر ${ControlListScreens.nameOf(x.requester!)} فقط':x.closedThisWeek==null?'':'أغلقت ${x.closedThisWeek} هذا الأسبوع',
      'support-ticket-title'=>t==null?'التذكرة':'تذكرة ${t.referenceNumber}',
      'support-ticket-reference'=>t?.referenceNumber??'—',
      'support-ticket-status'=>t==null?(x.busy?'جارٍ التحميل':'—'):supportStatus(t),
      'support-ticket-subject'=>t?.subject??'—',
      'support-ticket-requester'=>t?.requesterDisplayName??'—',
      'support-ticket-trip'=>t==null?'—':t.tripReference??'غير مرتبطة برحلة',
      'support-ticket-staff'=>t==null?'—':t.assignedStaffName??'لم تُسند بعد',
      'support-ticket-reply'=>t==null?'—':role=='control'?t.messages.last.body.replaceAll('\n',' '):
          t.messages.where((m)=>m.senderId!=x.actorId).lastOrNull?.body.replaceAll('\n',' ')??'بانتظار رد الدعم',
      'support-ticket-files'=>switch(t?.messages.expand((m)=>m.attachments??const <Attachment>[]).length??0){0=>'لا توجد مرفقات',1=>'صورة واحدة',final n=>'$n صور'},
      'support-edit-status'=>switch(x.editStatus){'open'=>'إعادة إلى الانتظار','inProgress'=>'قيد المعالجة','closed'=>'إغلاق التذكرة',_=>'—'},
      'support-edit-staff'=>x.editStatus=='open'?'بلا مسؤول':x.staffName??'—',
      _=>'—',
    };
  }
  void _beginSupport(String? category,[Trip? trip]){_support!.begin(category,trip:trip);field('support-message').clear();}
  Future<void> _supportContact(BuildContext c)async{
    final contact=await _support!.contact();
    if(!_currentRoute(c))return;
    final phone=contact?.phone,text=phone??contact?.uri;
    if(text==null){_notice(c,'رقم الدعم غير متاح الآن. افتح تذكرة وسنرد عليك.');return;}
    final call=await showDialog<bool>(context:c,builder:(d)=>AlertDialog(title:const Text('الاتصال بالدعم'),
      content:SelectableText(text,textDirection:TextDirection.ltr),actions:[
        TextButton(onPressed:()=>Navigator.pop(d,false),child:const Text('إغلاق')),
        if(phone!=null&&dependencies.dial!=null)FilledButton(key:const ValueKey('support-call'),onPressed:()=>Navigator.pop(d,true),child:const Text('اتصال')),
      ]));
    if(call==true&&!await dependencies.dial!(phone!)&&_currentRoute(c))_notice(c,'تعذر فتح الاتصال. اطلب الرقم $phone');
  }
  Future<void> _writeSupportMessage(BuildContext c)async{
    final value=await showDialog<String>(context:c,builder:(_)=>_MessageEditor(field('support-message').text));
    if(value==null||_disposed)return;
    field('support-message').text=value;notifyListeners();
  }
  Future<void> _conversation(BuildContext c,{bool reply=false})=>showModalBottomSheet<void>(context:c,isScrollControlled:true,
      builder:(_)=>TicketConversation(_support!,canReply:reply));
  Future<bool> _activateSupport(BuildContext c,int screen,ScreenAction action)async{
    final x=_support!;
    if(x.busy)return true;
    void failed(String text){if(_currentRoute(c))_notice(c,x.error??text);}
    switch(action.id){
      case 'support-category':
        final value=await chooseFrom(c,'نوع المشكلة',[for(final e in supportCategories.entries)(e.key,e.value)]);
        if(value!=null)x.chooseCategory(value);
        return true;
      case 'support-trip':
        final trips=await x.recentTrips();
        if(!_currentRoute(c))return true;
        if(trips.isEmpty){failed('لا توجد رحلات');return true;}
        final trip=await chooseFrom(c,'اختر الرحلة',[for(final t in trips)(t,'${t.destination.label} • ${_historyStatus(t)}')]);
        if(trip!=null)x.chooseTrip(trip);
        return true;
      case 'support-message':await _writeSupportMessage(c);return true;
      case 'support-image':
        final image=await _pickDocumentImage(c);
        if(image!=null)x.setImage(image);
        return true;
      case 'support-conversation'||'support-conversation-files':
        if(x.ticket!=null)await _conversation(c);
        return true;
      case 'support-status':
        final value=await chooseFrom(c,'الحالة',[('inProgress','قيد المعالجة'),if(x.may('closeTicket'))('closed','إغلاق التذكرة'),('open','إعادة إلى الانتظار')]);
        if(value!=null)x.chooseStatus(value);
        return true;
      case 'support-staff':
        final people=await x.colleagues();
        if(!_currentRoute(c))return true;
        final person=await chooseFrom(c,'المسؤول',[for(final p in people)(p,p.$2)]);
        if(person!=null)x.chooseStaff(person.$1,person.$2);
        return true;
    }
    if(action.id.startsWith('support-row-')){
      final rows=x.window(2),index=int.parse(action.id.split('-').last);
      if(index<rows.length){
        if(!await x.open(rows[index].id)){failed('تعذر فتح التذكرة');}
        else if(_currentRoute(c)){x.begin(null);await _conversation(c,reply:true);}
      }
      return true;
    }
    final t=action.target;
    if(role=='rider'&&screen==41){
      if(t==59)return false;
      if(action.id=='rider-41-fig-32:2602'){
        await _supportContact(c);
        if(!_currentRoute(c))return true;
        _beginSupport('safety',_cashBooking?.trip);
        _go(c,54);return true;
      }
      _beginSupport(switch(action.id){'rider-41-fig-32:2600'=>'trip','rider-41-fig-32:2604'=>'payment',_=>null});
      return false;
    }
    if(role=='rider'&&screen==59){_beginSupport(null);return false;}
    if(role=='captain'&&screen==17){
      if(t==27){_beginSupport(null);return false;}
      if(action.id=='captain-17-fig-19:2188'){await _supportContact(c);return true;}
      await x.load();
      if(!_currentRoute(c))return true;
      final rows=x.reader.items;
      if(rows.isEmpty){failed('لا توجد تذاكر بعد');return true;}
      final id=rows.length==1?rows.single.id:await chooseFrom(c,'تذاكري',[for(final r in rows)(r.id,'${r.subject} • ${supportStatus(r)}')]);
      if(id==null)return true;
      if(await x.open(id)){if(_currentRoute(c))_go(c,35);}else{failed('تعذر فتح التذكرة');}
      return true;
    }
    if(role=='captain'&&screen==35){
      if(x.ticket==null)return true;
      if(x.ticket!.status=='closed'){_notice(c,'التذكرة مغلقة. افتح تذكرة جديدة إذا احتجت المساعدة.');return true;}
      _beginSupport(null);return false;
    }
    if(role=='control'&&screen==19){
      if(action.id=='control-19-fig-19:2324'){await x.load(closed:!x.closedList,of:x.requester);if(x.error!=null)failed('');return true;}
      final rows=x.window(3),index=const{'control-19-fig-19:2318':0,'control-19-fig-19:2320':1,'control-19-fig-19:2322':2}[action.id]??9;
      if(index>=rows.length)return true;
      if(await x.open(rows[index].id)){if(_currentRoute(c))_go(c,41);}else{failed('تعذر فتح التذكرة');}
      return true;
    }
    if(role=='control'&&screen==41){
      if(x.ticket==null)return true;
      if(x.ticket!.status=='closed'){_notice(c,'التذكرة مغلقة');return true;}
      if(!x.may('updateTicket')||!x.may('addTicketMessage')){_notice(c,'الرد على التذاكر خارج صلاحياتك');return true;}
      field('support-message').clear();return false;
    }
    final message=_text('support-message');
    if(role=='control'&&screen==64){
      if(x.editStatus=='closed'&&message.isEmpty){_notice(c,'اكتب للعميل سبب الإغلاق أو الحل');return true;}
      final done=await x.save(message);
      if(!_currentRoute(c))return true;
      if(done){field('support-message').clear();Navigator.of(c).pop();}else{failed('تعذر حفظ التذكرة');}
      return true;
    }
    if(message.isEmpty||screen!=46&&x.category==null){_notice(c,screen==46?'اكتب ردك أولًا':'اختر الموضوع واكتب التفاصيل');return true;}
    if(screen==46){
      final sent=await x.reply(x.ticket!.id,message);
      if(!_currentRoute(c))return true;
      if(sent){field('support-message').clear();Navigator.of(c).pop();}else{failed('تعذر إرسال الرد');}
      return true;
    }
    final created=await x.submit(message);
    if(!_currentRoute(c))return true;
    if(created==null){failed('تعذر إرسال الطلب');return true;}
    field('support-message').clear();
    _notice(c,'وصل طلبك إلى الدعم برقم ${created.referenceNumber}');
    if(role=='captain')await x.open(created.id);
    if(_currentRoute(c))_go(c,t!,replace:true);
    return true;
  }
  AuditLogController? _audit;
  static const _auditRows={'control-24-fig-32:2870':0,'control-24-fig-32:2872':1,'control-24-fig-32:2874':2,'control-24-fig-32:2876':3};
  String _auditText(String key){
    final x=_audit;
    if(key.startsWith('control-audit-detail-')){
      final d=x?.detail;
      if(d==null)return key.endsWith('action')&&x?.busy==true?'جارٍ التحميل':'—';
      return switch(key){
        'control-audit-detail-action'=>auditAction(d.event.action),
        'control-audit-detail-actor'=>d.actorDisplayName,
        'control-audit-detail-before'=>auditValue(d.event.action,d.previousValue),
        'control-audit-detail-after'=>auditValue(d.event.action,d.newValue),
        _=>auditTime(d.event.occurredAt),
      };
    }
    final index=int.parse(key.split('-').last),rows=x?.rows??const <AuditEvent>[];
    if(index<rows.length){
      final e=rows[index];
      return key.contains('-title-')?auditAction(e.action):'${e.actorDisplayName} • ${auditTime(e.occurredAt)}';
    }
    if(index!=0||!key.contains('-title-'))return '';
    return x?.busy==true?'جارٍ التحميل':x?.canList!=true?'سجل التدقيق غير متاح':x?.error!=null?'تعذر تحميل السجل':'لا توجد أحداث';
  }
  StaffAccessController? _staff;
  static const _staffGroups=['عرض الرحلات','إعادة تعيين الكابتن','تعديل التسعير','اعتماد التسويات','عرض التقارير','إدارة المستخدمين'];
  static const _staffRows={'control-23-fig-19:2346':0,'control-23-fig-19:2348':1,'control-23-fig-19:2350':2,'control-23-fig-19:2352':3};
  Widget _staffValue(String key,Text original){
    final x=_staff,index=int.tryParse(key.split('-').last)??-1;
    if(x==null)return _replacement(original,'غير متاح');
    if(key.startsWith('control-staff-role-')){
      final role=index<x.roles.length?x.roles[index]:null,title=key.contains('-title-');
      if(role==null)return _replacement(original,!title?'':index!=0?'':x.busy?'جارٍ التحميل':'الأدوار غير متاحة');
      return _replacement(original,title?role.name:role.description??'');
    }
    if(key.startsWith('control-role-value-')){
      return _replacement(original,x.selected==null?'—':switch(x.allowed(index)){true=>'مسموح',false=>'غير مسموح',null=>'مسموح جزئيًا'});
    }
    return switch(key){
      'control-role-name'=>_replacement(original,x.selected?.name??'اختر دورًا'),
      'control-staff-name'=>_input(key,original,length:100,enabled:!x.busy),
      'control-staff-email'=>_input(key,original,length:254,enabled:!x.busy,keyboard:TextInputType.emailAddress),
      'control-staff-role'=>_replacement(original,x.draftRole?.name??'اختر الدور'),
      'control-staff-city'=>_replacement(original,x.draftCity?.name??'اختر المدينة'),
      _=>_replacement(original,'—'),
    };
  }
  Future<bool> _activateStaff(BuildContext c,int screen,ScreenAction action)async{
    final x=_staff!;
    if(x.busy)return true;
    if(screen==23){
      if(action.target==35){if(x.canCreate)return false;_notice(c,'إضافة الموظفين خارج صلاحياتك');return true;}
      final index=_staffRows[action.id]??-1;
      if(index<0||index>=x.roles.length)return true;
      final role=x.roles[index];
      x.select(role);
      final edit=await showModalBottomSheet<bool>(context:c,isScrollControlled:true,builder:(_)=>StaffRoleSheet(x,role));
      if(edit==true&&_currentRoute(c))_go(c,44);
      return true;
    }
    if(screen==44){
      if(action.id.startsWith('control-44-group-')){
        if(!x.canEditRole){_notice(c,'تعديل الأدوار خارج صلاحياتك');}
        else{x.toggle(int.parse(action.id.split('-').last));}
        return true;
      }
      if(!x.changed){_notice(c,'لم تتغير أي صلاحية');return true;}
      if(await x.saveRole()){if(_currentRoute(c))_go(c,49,replace:true);}
      else if(_currentRoute(c)){_notice(c,x.error??'تعذر حفظ الصلاحيات');}
      return true;
    }
    if(action.id=='control-35-role'){
      final role=await chooseFrom(c,'الدور',[for(final r in x.roles)if(!x.isOwner(r))(r,r.name)]);
      if(role!=null)x.chooseRole(role);
      return true;
    }
    if(action.id=='control-35-city'){
      final city=await chooseFrom(c,'المدينة',[for(final v in x.cities)(v,v.name)]);
      if(city!=null)x.chooseCity(city);
      return true;
    }
    final name=_text('control-staff-name'),email=_text('control-staff-email');
    if(name.length<2||!email.contains('@')||x.draftRole==null||x.draftCity==null){
      _notice(c,'أكمل الاسم والبريد والدور والمدينة');return true;
    }
    final created=await x.create(name,email);
    if(!_currentRoute(c))return true;
    if(created==null){_notice(c,x.error??'تعذر إنشاء الحساب');return true;}
    field('control-staff-name').clear();field('control-staff-email').clear();
    if(created.activationCode!=null)await showActivation(c,created);
    if(_currentRoute(c))_go(c,49,replace:true);
    return true;
  }
  CaptainJoiningController? _joining;
  static const _vehicleFields=['captain-vehicle-make','captain-vehicle-model','captain-vehicle-plate','captain-vehicle-year'];
  Widget _joiningValue(String key,Text original){
    final x=_joining;
    if(x==null||auth.session==null)return _replacement(original,key=='captain-join-submit'?original.data!:'غير متاح');
    final enabled=x.ready;
    String file(JoiningFile? f)=>f==null?'إرفاق صورة':
        'تم الاختيار • حتى ${f.expiresAt.year}/${f.expiresAt.month.toString().padLeft(2,'0')}/${f.expiresAt.day.toString().padLeft(2,'0')}';
    return switch(key){
      'captain-join-name'=>_input(key,original,length:100,enabled:enabled,hint:'اكتب اسمك كما في الهوية'),
      'captain-join-phone'=>_replacement(original,x.captain?.phone??'—'),
      'captain-join-city'=>_replacement(original,x.city?.name??(x.busy?'جارٍ التحميل':'اختر المدينة')),
      'captain-join-number'=>_input(key,original,length:14,digits:true,enabled:enabled,keyboard:TextInputType.number),
      'captain-join-identity'=>_replacement(original,file(x.identity)),
      'captain-join-license'=>_replacement(original,file(x.license)),
      'captain-join-submit'=>_replacement(original,x.busy?'جارٍ الرفع والفحص':original.data!),
      'captain-vehicle-year'=>_input(key,original,length:4,digits:true,enabled:enabled,keyboard:TextInputType.number),
      _=>_input(key,original,length:key=='captain-vehicle-plate'?64:100,enabled:enabled),
    };
  }
  Future<void> _enterJoining(BuildContext c,int screen)async{
    final x=_joining!;
    await Future<void>.delayed(Duration.zero);
    if(!_currentRoute(c)||!await x.load()){
      if(_currentRoute(c)&&x.error!=null&&screen!=53)_notice(c,x.error!);
      return;
    }
    if(!_currentRoute(c))return;
    final next=switch(x.step){JoiningStep.profile=>23,JoiningStep.identity=>24,JoiningStep.vehicle=>25,_=>null};
    if(screen==53){if(next!=null)_go(c,next);return;}
    if(screen==23&&_text('captain-join-name').isEmpty)field('captain-join-name').text=x.captain!.fullName;
    final v=x.captain?.vehicle;
    if(screen==25&&v!=null){
      for(final (i,value) in [v.make,v.model,v.plate,'${v.manufactureYear}'].indexed){field(_vehicleFields[i]).text=value;}
    }
  }
  Future<bool> _activateJoining(BuildContext c,int screen,ScreenAction action)async{
    final x=_joining!;
    if(x.busy)return true;
    if(x.captain==null){_notice(c,x.error??'تعذر تحميل بياناتك');unawaited(_enterJoining(c,screen));return true;}
    if(action.id=='captain-23-city'){await _chooseCity(c);return true;}
    if(action.id=='captain-24-identity'||action.id=='captain-24-license'){
      final license=action.id.endsWith('license');
      final image=await _pickDocumentImage(c);
      if(image==null||!c.mounted||!_currentRoute(c))return true;
      final expiry=await _pickExpiry(c,license?'تاريخ انتهاء الرخصة':'تاريخ انتهاء الهوية');
      if(expiry!=null&&_currentRoute(c))x.attach(image,expiry,license:license);
      return true;
    }
    if(screen==23){
      if(_text('captain-join-name').length<2||x.city==null){_notice(c,'اكتب اسمك الكامل واختر المدينة');return true;}
      if(await x.register(_text('captain-join-name'))){if(_currentRoute(c))_go(c,24,replace:true);}
      else if(_currentRoute(c)){_notice(c,x.error??'تعذر حفظ التسجيل');}
      return true;
    }
    if(screen==24){
      final number=_text('captain-join-number');
      if(number.length<8||x.identity==null||x.license==null){_notice(c,'اكتب الرقم الوطني وأرفق صورتي الهوية والرخصة');return true;}
      if(await x.submitIdentity(number)){
        if(_disposed)return true;
        field('captain-join-number').clear();
        if(_currentRoute(c)){_notice(c,'أُرسلت الهوية والرخصة للمراجعة');_go(c,25,replace:true);}
      }else if(_currentRoute(c)){_notice(c,x.error??'تعذر إرسال الهوية');}
      return true;
    }
    await _saveVehicle(c);return true;
  }
  Future<void> _chooseCity(BuildContext c)async{
    final x=_joining!;
    final city=await showModalBottomSheet<City>(context:c,builder:(sheet)=>SafeArea(child:ListView(shrinkWrap:true,children:[
      for(final city in x.cities)ListTile(key:ValueKey('city-${city.id}'),title:Text(city.name),onTap:()=>Navigator.pop(sheet,city)),
    ])));
    if(city!=null&&!_disposed)x.chooseCity(city);
  }
  Future<void> _saveVehicle(BuildContext c)async{
    final x=_joining!,values=[for(final f in _vehicleFields)_text(f)],year=int.tryParse(values[3]);
    if(values.any((v)=>v.isEmpty)||year==null||year<1980||year>DateTime.now().year+1){
      _notice(c,'أكمل الماركة والموديل ورقم اللوحة وسنة صنع صحيحة');return;
    }
    if(x.categories.isEmpty){_notice(c,'لا توجد فئات مركبات متاحة الآن');return;}
    final previous=x.captain?.vehicle;
    final extra=await showModalBottomSheet<(VehicleCategory,String)>(context:c,isScrollControlled:true,
        builder:(_)=>_VehicleDetailsSheet(x.categories,previous));
    if(extra==null||!_currentRoute(c))return;
    final (category,color)=extra;
    final done=await x.saveVehicle(VehicleInput(categoryId:category.id,make:values[0],model:values[1],plate:values[2],
      color:color,seats:category.seats,manufactureYear:year));
    if(!_currentRoute(c))return;
    if(!done){_notice(c,x.error??'تعذر حفظ المركبة');return;}
    _notice(c,'حُفظت المركبة. ارفع وثائقها لتكتمل المراجعة');
    _go(c,16,replace:true);
  }
  CaptainDocumentsController? _ownDocuments;
  int _documentOffset=0;
  List<String> get _documentKinds=>dependencies.documentKindLabels.keys.toList();
  String? _documentKindAt(int index){
    final at=_documentOffset+index;
    return index>=0&&at<_documentKinds.length?_documentKinds[at]:null;
  }
  Widget _documentValue(String key,Text original){
    final x=_ownDocuments;
    if(x==null)return _replacement(original,key.contains('-title-')?original.data??'':'غير متاح');
    if(key.startsWith('captain-document-title-')||key.startsWith('captain-document-state-')){
      final kind=_documentKindAt(int.parse(key.split('-').last));
      if(kind==null)return _replacement(original,'');
      if(key.contains('-title-'))return _replacement(original,x.kinds[kind]!);
      final document=x.documentFor(kind);
      return _replacement(original,document!=null?_documentState(document):
          x.loaded?'لم تُرفع بعد':x.busy?'جارٍ التحميل':'تعذر التحميل');
    }
    if(key=='captain-document-refusal'||key=='captain-document-pending'){
      final d=x.current,reason=d?.rejectionReason;
      final text=key=='captain-document-pending'?original.data!:
          d==null?'الوثيقة غير متاحة':
          [dependencies.documentRejectionReasons[reason]??'لم تُقبل الوثيقة',?d.reuploadInstructions].join('. ');
      return Tooltip(message:text,child:Text(text,style:original.style,textDirection:original.textDirection,
        textAlign:original.textAlign,textHeightBehavior:original.textHeightBehavior,
        maxLines:2,overflow:TextOverflow.ellipsis));
    }
    final e=x.expiry;
    return _replacement(original,switch(key){
      'captain-document-kind'=>x.kinds[x.kind]??'اختر الوثيقة من القائمة',
      'captain-document-expiry'=>e==null?'اختر التاريخ':'${e.year}/${e.month.toString().padLeft(2,'0')}/${e.day.toString().padLeft(2,'0')}',
      'captain-document-image'=>x.hasImage?'تم اختيار الصورة':'إرفاق ملف واضح',
      'captain-document-submit'=>x.busy?'جارٍ الرفع والفحص':'إرسال للمراجعة',
      _=>'—',
    });
  }
  Future<void> _loadOwnDocuments(BuildContext c)async{
    await _ownDocuments!.load();
    if(_ownDocuments!.error!=null&&_currentRoute(c))_notice(c,_ownDocuments!.error!);
  }
  Future<DateTime?> _pickExpiry(BuildContext c,String help){
    final now=DateTime.now(),tomorrow=DateTime(now.year,now.month,now.day+1);
    return showDatePicker(context:c,firstDate:tomorrow,lastDate:DateTime(now.year+20,now.month,now.day),
        initialDate:tomorrow,helpText:help);
  }
  Future<void> _chooseExpiry(BuildContext c)async{
    final date=await _pickExpiry(c,'تاريخ انتهاء الوثيقة');
    if(date!=null&&!_disposed&&_currentRoute(c))_ownDocuments!.setExpiry(date);
  }
  Future<void> _chooseDocumentImage(BuildContext c)async{
    final image=await _pickDocumentImage(c);
    if(image!=null)_ownDocuments!.setImage(image);
  }
  Future<PickedImage?> _pickDocumentImage(BuildContext c)async{
    final camera=await showModalBottomSheet<bool>(context:c,builder:(sheet)=>SafeArea(child:Column(
      mainAxisSize:MainAxisSize.min,children:[
        ListTile(key:const ValueKey('document-image-camera'),leading:const Icon(Icons.photo_camera_outlined),
          title:const Text('التقاط صورة'),onTap:()=>Navigator.pop(sheet,true)),
        ListTile(key:const ValueKey('document-image-gallery'),leading:const Icon(Icons.photo_library_outlined),
          title:const Text('اختيار من الصور'),onTap:()=>Navigator.pop(sheet,false)),
      ])));
    if(camera==null||_disposed||!_currentRoute(c))return null;
    try{
      final bytes=await dependencies.documentImages!(camera:camera);
      if(bytes!=null&&!_disposed&&_currentRoute(c))return PickedImage(bytes);
    }on FormatException catch(e){if(_currentRoute(c))_notice(c,e.message);}
    on PlatformException{if(_currentRoute(c))_notice(c,'تعذر الوصول إلى الصور. تحقق من الأذونات.');}
    return null;
  }
  Future<bool> _activateOwnDocuments(BuildContext c,int screen,ScreenAction action)async{
    final x=_ownDocuments!;
    if(action.target==null)return false;
    if(screen==16){
      final kind=_documentKindAt(_ownDocumentRows[action.id]??-1);
      if(kind==null||x.busy||!x.loaded)return true;
      x.choose(kind);
      _go(c,switch(x.current?.status){'pending'=>36,'rejected'=>37,_=>34});
      return true;
    }
    if(screen==36&&action.target==16){
      Navigator.of(c).popUntil((r)=>r.settings.name=='/screen/16'||r.isFirst);return true;
    }
    if(screen==37&&action.target==34)return x.kind==null;
    if(screen==34){
      if(!x.canEdit)return true;
      if(action.id=='captain-34-expiry')await _chooseExpiry(c);
      else if(action.id=='captain-34-image')await _chooseDocumentImage(c);
      else if(!x.canSubmit)_notice(c,'اختر تاريخ الانتهاء وأرفق صورة الوثيقة');
      else{
        final done=await x.submit();
        if(!_currentRoute(c))return true;
        if(done){_notice(c,'أُرسلت الوثيقة للمراجعة');
          Navigator.of(c).popUntil((r)=>r.settings.name=='/screen/16'||r.isFirst);}
        else{_notice(c,x.error??'تعذر إرسال الوثيقة');}
      }
      return true;
    }
    _notice(c,'هذه العملية غير متاحة بعد');return true;
  }
  static const _ownDocumentRows={
    'captain-16-fig-19:2176':0,'captain-16-fig-19:2178':1,'captain-16-fig-19:2180':2,'captain-16-fig-19:2182':3,
  };
  static const _reviewRowTops=[115.0,191.0,267.0];
  Widget _reviewValue(String key,Text original){
    final r=_review,d=r?.target;
    if(key=='control-document-instructions')return _input(key,original,length:500,hint:'اختياري',
        enabled:d!=null&&r?.busy!=true);
    if(key=='control-document-reason')return PopupMenuButton<String>(
      key:const ValueKey('design-field-document-reason'),enabled:d!=null&&r?.busy!=true,
      padding:EdgeInsets.zero,tooltip:'سبب الرفض',
      onSelected:(value){if(!_disposed)r?.chooseReason(value);},
      itemBuilder:(_)=>[for(final e in (r?.reasons??const <String,String>{}).entries)
        PopupMenuItem<String>(value:e.key,child:Text(e.value))],
      child:_replacement(original,r?.reasons[r.reasonCode]??'اختر السبب'));
    final captain=_captains?.selected;
    return _replacement(original,switch(key){
      'control-document-captain'=>captain==null?'الكابتن غير متاح':_captainName(captain),
      'control-document-kind'=>d==null?'افتح ملف الوثيقة أولًا':dependencies.documentKindLabels[d.kind]??d.kind,
      'control-document-confirm'=>r?.busy==true?'جارٍ التنفيذ':'تأكيد الرفض',
      _=>'—',
    });
  }
  Future<void> _openDocumentFile(BuildContext c,Document d)async{
    final r=_review!;
    final bytes=await r.open(d);
    if(!_currentRoute(c))return;
    if(bytes==null){_notice(c,r.error??'الملف غير متاح');return;}
    await showDialog<void>(context:c,builder:(dialog)=>Dialog(
      key:const ValueKey('document-file-viewer'),insetPadding:const EdgeInsets.all(16),
      child:Column(mainAxisSize:MainAxisSize.min,children:[
        Flexible(child:InteractiveViewer(maxScale:6,child:Image.memory(bytes,fit:BoxFit.contain,
          semanticLabel:dependencies.documentKindLabels[d.kind],
          errorBuilder:(_,_,_)=>const Padding(padding:EdgeInsets.all(24),child:Text('تعذر عرض الصورة'))))),
        if(r.nationalNumber!=null)Padding(padding:const EdgeInsets.only(top:12),
          child:SelectableText('الرقم الوطني المُدخل: ${r.nationalNumber}',textDirection:TextDirection.rtl)),
        TextButton(onPressed:()=>Navigator.pop(dialog),child:const Text('إغلاق')),
      ])));
  }
  Future<void> _approveDocuments(BuildContext c)async{
    final r=_review!;
    if(!r.canDecide){_notice(c,'اعتماد الوثائق خارج صلاحياتك');return;}
    final result=await r.approve();
    if(!_currentRoute(c))return;
    if(result==ApprovalResult.captain){_go(c,49,replace:true);return;}
    await _captains?.loadDocuments();
    if(_currentRoute(c))_notice(c,result==ApprovalResult.documentsOnly?
        'اعتُمدت الوثائق، واعتماد الكابتن خارج صلاحياتك':r.error??'تعذر اعتماد الوثائق');
  }
  Future<void> _rejectDocument(BuildContext c)async{
    final r=_review!;
    if(!r.canReject){_notice(c,r.target==null?'افتح ملف الوثيقة أولًا':'اختر سبب الرفض');return;}
    final done=await r.reject(_text('control-document-instructions'));
    if(!_currentRoute(c))return;
    if(done){field('control-document-instructions').clear();_go(c,49,replace:true);}
    else{_notice(c,r.error??'تعذر رفض الوثيقة');}
  }
  Future<void> _readCaptains(BuildContext c,Future<void> Function() read)async{
    await read();
    final error=_captains?.error;
    if(error!=null&&_currentRoute(c))_notice(c,error);
  }
  static const _cancelRow='control-40-local-5-69-20-272',_proceed='control-40-local-5-69-20-754';
  OperatorCancellationController? _operatorCancel;
  Future<void> _chooseCancellation(BuildContext c,Trip t)async{
    final x=_operatorCancel;
    if(x==null||!x.canQuote(t)||!_currentRoute(c))return;
    final size=MediaQuery.sizeOf(c);
    final reason=await showMenu<String>(context:c,
      position:RelativeRect.fromLTRB(size.width*.1,size.height*.35,size.width*.1,0),
      items:[for(final e in x.reasons.entries)PopupMenuItem<String>(value:e.key,child:Text(e.value))]);
    if(reason==null||!_currentRoute(c)||_controlTrips?.selected?.version!=t.version)return;
    if(!await x.quote(t,reason)&&_currentRoute(c)){
      _notice(c,x.error??'تعذر حساب الإلغاء');
      await _controlTrips?.refreshSelected();
    }
  }
  Future<void> _confirmCancellation(BuildContext c,Trip t)async{
    final x=_operatorCancel;
    if(x==null||!x.canConfirm(t)||!_currentRoute(c))return;
    final done=await x.confirm(t);
    if(!_currentRoute(c))return;
    if(done){
      _notice(c,'أُلغيت الرحلة');
      Navigator.of(c).popUntil((route)=>route.settings.name=='/screen/3'||route.isFirst);
      return;
    }
    _notice(c,x.error??'تعذر إلغاء الرحلة');
    if(!x.unresolvedFor(t))await _controlTrips?.refreshSelected();
  }
  TripReassignmentController? _reassign;
  static const _reassignRows=[
    Rect.fromLTWH(20,132,350,65),Rect.fromLTWH(20,208,350,65),Rect.fromLTWH(20,284,350,65),
  ];
  static String _minutes(int seconds){
    final n=(seconds+59)~/60;
    return n==1?'دقيقة':n==2?'دقيقتان':n<=10?'$n دقائق':'$n دقيقة';
  }
  String _reassignText(String key){
    final r=_reassign,t=r?.trip;
    if(key=='control-reassign-reference')return t==null?'الرحلة غير متاحة':'الرحلة ${t.referenceNumber}';
    if(key=='control-reassign-confirm'){
      return r?.busy==true?'جارٍ التحقق':r?.unresolved==true?'إعادة المحاولة':'تأكيد إعادة التعيين';
    }
    final index=int.tryParse(key.split('-').last)??-1,rows=r?.rows??const <DispatchCandidate>[];
    final name=key.startsWith('control-reassign-name-');
    if(index<0||index>=rows.length){
      if(!name||index!=0)return '';
      return r?.busy==true?'جارٍ البحث عن الكباتن':r?.error!=null?'تعذر تحميل الكباتن':
          t==null?'إعادة التعيين غير متاحة':'لا يوجد كباتن مؤهلون الآن';
    }
    final row=rows[index];
    return name?row.displayName:'${_minutes(row.pickupEtaSeconds)} • '
        '${row.rating?.toStringAsFixed(1)??'بدون تقييم'} • متاح';
  }
  Widget _reassignReason(Text original){
    final r=_reassign,code=r?.reasonCode;
    return PopupMenuButton<String>(
      key:const ValueKey('design-field-reassign-reason'),
      enabled:r?.canChoose==true,padding:EdgeInsets.zero,tooltip:'سبب التدخل',
      onSelected:(value){if(!_disposed)r?.chooseReason(value);},
      itemBuilder:(_)=>[for(final e in (r?.reasons??const <String,String>{}).entries)
        PopupMenuItem<String>(value:e.key,child:Text(e.value))],
      child:_replacement(original,code==null?'اختر السبب':r!.reasons[code]!),
    );
  }
  Future<void> _loadReassignment(BuildContext c,Future<void> Function() read)async{
    await read();
    final error=_reassign?.error;
    if(error!=null&&_currentRoute(c))_notice(c,error);
  }
  Future<void> _submitReassignment(BuildContext c)async{
    final r=_reassign,h=_controlTrips;
    if(r==null||h==null||!r.canSubmit||!_currentRoute(c))return;
    final result=await r.submit();
    if(!_currentRoute(c))return;
    if(result!=null){
      _notice(c,'أُرسل العرض إلى الكابتن البديل وبانتظار قبوله');
      Navigator.of(c).popUntil((route)=>route.settings.name=='/screen/3'||route.isFirst);
      return;
    }
    _notice(c,r.error??'تعذر إعادة التعيين');
    if(!r.needsRefresh)return;
    // A refusal means the trip or captain changed: show current facts only.
    final ok=await h.refreshSelected();
    if(!_currentRoute(c))return;
    if(ok&&h.selected!=null&&r.open(h.selected!)){await _loadReassignment(c,r.load);}
    else{r.close();}
  }
  Future<void> _openControlTrip(BuildContext c,Trip row)async{
    final h=_controlTrips;
    if(h==null||!h.canDetail||h.busy||!_currentRoute(c))return;
    if(!await h.select(row)){
      if(_currentRoute(c))_notice(c,h.error??'الرحلة غير متاحة');
      return;
    }
    if(!_currentRoute(c)||h.selected==null)return;
    try{await Navigator.of(c).pushNamed('/screen/4');}
    finally{if(!_disposed){h.clearSelection();await h.load();}}
  }
  Future<void> _openControlTripSection(BuildContext c,int screen)async{
    final h=_controlTrips;
    if(h==null||!h.canDetail||h.busy||!_currentRoute(c))return;
    if(!await h.refreshSelected()){
      if(_currentRoute(c))_notice(c,h.error??'الرحلة غير متاحة');
      return;
    }
    if(!_currentRoute(c)||h.selected==null)return;
    _controlEventOffset=0;notifyListeners();
    await Navigator.of(c).pushNamed('/screen/$screen');
    if(_currentRoute(c)&&!_disposed)await h.refreshSelected();
  }

  int get _historyScreen=>role=='rider'?26:12;
  int get _historyDetailScreen=>role=='rider'?9:30;
  Trip? _historyRow(int index){
    final rows=_history?.rows??const <Trip>[];
    return index>=0&&index<rows.length?rows[index]:null;
  }
  String _historyStatus(Trip t)=>switch(t.status){
    'searching'=>'قيد البحث','assigned'||'arriving'=>'الكابتن في الطريق',
    'arrived'=>'وصل الكابتن','inProgress'=>'جارية','completed'=>'مكتملة','cancelled'=>'ملغاة','noShow'=>'بلاغ عدم حضور',_=>'غير متاحة',
  };
  String _historyTitle(Trip t)=>role=='rider'?t.destination.label:'الرحلة ${t.referenceNumber}';
  String _historyText(String key){
    final history=_history;
    final parts=key.split('-');
    if(parts.length==3&&parts[1]=='row'){
      final index=int.tryParse(parts[2])??-1;
      return _historyRowText(index,true);
    }
    if(parts.length==3&&parts[1]=='status'){
      final index=int.tryParse(parts[2])??-1;
      return _historyRowText(index,false);
    }
    final t=history?.selected;
    if(!_historyViewing||t==null)return key=='history-reference'?'الرحلة غير متاحة':'—';
    return switch(key){
      'history-reference'=>'الرحلة ${t.referenceNumber}',
      'history-pickup'=>t.pickup.label,
      'history-destination'=>t.destination.label,
      'history-measurement'=>t.actualDistanceMeters==null||t.actualDurationSeconds==null?'غير متاح':
        '${(t.actualDistanceMeters!/1000).toStringAsFixed(1)} كم • ${(t.actualDurationSeconds!+59)~/60} دقيقة',
      'history-fare'=>t.finalFare==null?'—':_money(t.finalFare!),
      'history-commission'||'history-net'=>t.status=='completed'&&_insight!=null?
        _insight!.tripMoney(key.replaceFirst('history','captain-trip'),t.id):'غير متاح',
      'history-report'=>_support==null?'الخدمة غير متاحة':'الإبلاغ عن مشكلة',
      _=>'—',
    };
  }
  String _historyRowText(int index,bool title){
    final t=_historyRow(index);
    if(t==null){
      if(!title||index!=0)return '';
      final h=_history;
      return h?.busy==true?'جارٍ تحميل الرحلات':h?.error!=null?'تعذر تحميل الرحلات':'لا توجد رحلات';
    }
    return title?_historyTitle(t):
      t.status=='completed'&&t.finalFare!=null?'${_historyStatus(t)} • ${_money(role=='rider'?tripDue(t):t.finalFare!)}':_historyStatus(t);
  }
  int? _historyIndex(ScreenAction a){
    return (role=='rider'?const {'rider-26-fig-19:2096':0,'rider-26-fig-19:2098':1,'rider-26-fig-19:2100':2}:
        const {'captain-12-fig-19:2164':0,'captain-12-fig-19:2166':1,'captain-12-fig-19:2168':2})[a.id];
  }
  Future<void> _openHistory(BuildContext c,Trip row)async{
    final h=_history;
    if(h==null||h.busy||_historyViewing||!_currentRoute(c))return;
    if(!await h.select(row)){
      if(_currentRoute(c))_notice(c,h.error??'تعذر تحميل الرحلة');
      return;
    }
    if(!_currentRoute(c)||h.selected==null)return;
    _historyViewing=true;notifyListeners();
    if(role=='captain'&&h.selected!.status=='completed')unawaited(_insight?.loadTrip(h.selected!.id,again:true));
    try{
      await Navigator.of(c).pushNamed('/screen/$_historyDetailScreen');
    }finally{
      _historyViewing=false;
      if(!_disposed){h.clearSelection();notifyListeners();}
    }
  }

  Map<String,String> get _cancelReasons {
    final configured = dependencies.riderFareQualification?.cancellationReasons ?? const <String,String>{};
    if (configured.length > 32 || configured.entries.any((e)=>e.key.isEmpty ||
        e.key.length > 128 || e.key.trim() != e.key || e.value.trim().isEmpty)) return const {};
    return configured;
  }

  Widget _cancellationSelector(Text original) {
    final booking = _cashBooking;
    final current = booking?.cancellation;
    final label = current == null ? (_cancelReasons.isEmpty ? 'الأسباب غير مهيأة' : 'اختر السبب')
        : _cancelReasons[current.reasonCode] ?? 'سبب غير متاح';
    return PopupMenuButton<String>(
      key: const ValueKey('design-field-cancellation-reason'),
      enabled: booking?.canRequestCancellation == true && booking?.busy == false &&
          booking?.cancellationUnresolved == false && _cancelReasons.isNotEmpty,
      padding: EdgeInsets.zero,
      onSelected: (reason) { if (!_disposed && _cancelReasons.containsKey(reason)) booking?.quoteCancellation(reason); },
      itemBuilder: (_) => _cancelReasons.entries.map((e)=>PopupMenuItem<String>(
        value:e.key,child:Text(e.value))).toList(),
      child: _replacement(original,label),
    );
  }

  String _receiptText(String key) {
    final receipt = _historyViewing?_history?.receipt:_cashBooking?.receipt;
    if (receipt == null) return key == 'receipt-title' ? 'الإيصال غير متاح' : '—';
    return switch(key) {
      'receipt-title' => 'فاتورة الرحلة ${receipt.receiptNumber}',
      'receipt-fare' => _money(receipt.fare), 'receipt-wait' => _money(receipt.waitingFee),
      'receipt-tip' => _money(receipt.tip), 'receipt-discount' => _money(receipt.discount),
      'receipt-paid' => _money(receipt.paid), _ => '—',
    };
  }

  CaptainDutyController? _duty;
  int? _confirmedDutyEntry;
  CaptainDispatchController? _dispatch;
  CaptainLocationPublisher? _gps;
  bool _gpsOfferHeld=false, _gpsOfferLoading=false, _dutyChanging=false;

  void _syncGps() {
    final gps=_gps;
    if (gps==null) return;
    final status=_dispatch?.trip?.status;
    final active=['assigned','arriving','arrived','inProgress'].contains(status);
    final duty=_duty?.data;
    gps.require(active || (status==null && (duty?.availability=='online' ||
        duty?.availability=='break' && duty?.resumeMode=='automatic')));
    gps.setMeteredTrip(status=='inProgress'?_dispatch?.trip?.id:null);
    // Expiration is bounded by the original server offer. Do not suppress
    // heartbeats indefinitely after the user abandons the offer screen.
    if (_gpsOfferHeld && !_gpsOfferLoading &&
        (_dispatch?.offer==null || _dispatch?.expired==true)) {
      _gpsOfferHeld=false;
      gps.release();
    }
  }

  void _releaseGpsOffer() {
    if (!_gpsOfferHeld) return;
    _gpsOfferHeld=false; _gps?.release();
  }

  String? _rejectReason;

  int? _captainTripScreen() => switch (_dispatch?.trip?.status) {
    'assigned' || 'arriving' => 3,
    'arrived' => _dispatch?.pendingKind=='start'?5:4,
    'inProgress' => 6,
    'completed' => 7,
    'cancelled' || 'noShow' => 1,
    _ => null,
  };

  bool _recovering=false;
  Future<bool> _recoverTrip(BuildContext c) async {
    if(!dependencies.enableTripRecovery)return true;
    final rider=_cashBooking, captain=_dispatch;
    if(rider?.recoveryRequired!=true&&captain?.recoveryRequired!=true)return true;
    if(_recovering||!_currentRoute(c))return false;
    _recovering=true;
    try {
      final ok=rider!=null?await rider.recover():await captain!.recover();
      if(!_currentRoute(c))return false;
      if(!ok) {
        _notice(c,rider?.error??captain?.error??'تعذر التحقق من الرحلة السابقة');
        return false;
      }
      final next=rider!=null?_riderTripScreen():_captainTripScreen();
      if(next!=null) {
        if(captain?.needsOriginalStartCode==true) {
          _notice(c,'أعد إدخال رمز البدء الأصلي للتحقق من الطلب السابق');
        }
        _go(c,next,replace:true);
        return false;
      }
      return true;
    } finally {_recovering=false;}
  }

  Future<void> _openOffer(BuildContext c) async {
    final d = _dispatch;
    if (d == null || d.busy || !_currentRoute(c)) return;
    if (dependencies.enableTripRecovery && !await _recoverTrip(c)) return;
    final current = _captainTripScreen();
    if (current != null) {
      if (current != 1) _go(c,current);
      else _notice(c,'الرحلة ألغيت');
      return;
    }
    if (d.unresolved) {
      _go(c,d.pendingKind == 'reject' ? 52 : 2); return;
    }
    if (_duty?.data == null) await _duty?.load();
    if (!_currentRoute(c)) return;
    if (_duty?.data?.availability != 'online') {
      _notice(c,'تحقق من توفر الكابتن أولاً'); return;
    }
    final gps=_gps;
    if (gps!=null) {
      if (_gpsOfferLoading) return;
      _gpsOfferLoading=true;
      try {
        if (!await gps.authorize() || !_currentRoute(c)) {
          if (_currentRoute(c)) _notice(c,gps.error ?? 'اسمح بالموقع الدقيق');
          return;
        }
        if (!gps.fresh) {
          final sent=await gps.ensureFresh();
          if (_currentRoute(c)) _notice(c,sent?'تم تحديث الموقع؛ تحقق من العروض مجددًا':gps.error ?? 'تعذر تحديث الموقع');
          return;
        }
        _gpsOfferHeld=true;
        await gps.hold();
        if (!_currentRoute(c)) { _releaseGpsOffer(); return; }
      } finally { _gpsOfferLoading=false; }
    }
    _gpsOfferLoading=true;
    final ok = await d.loadOffer();
    _gpsOfferLoading=false;
    if (!_currentRoute(c)) { _releaseGpsOffer(); return; }
    if (!ok || d.offer==null || d.expired) _releaseGpsOffer();
    if (ok && d.offer != null && !d.expired) {
      _rejectReason = null; _go(c,2);
    } else {
      _notice(c,d.error ?? 'لا توجد عروض متاحة الآن');
    }
  }

  Future<void> _respondOffer(BuildContext c,{required bool accept}) async {
    final d = _dispatch!;
    if (d.busy) return;
    if (d.unresolved && d.pendingKind != (accept ? 'accept' : 'reject')) {
      _notice(c,'تحقق من نتيجة العملية السابقة أولاً'); return;
    }
    if (!accept && _rejectReason == null && !d.unresolved) {
      _notice(c,'اختر سبب الرفض'); return;
    }
    if (d.expired && !d.unresolved) { _releaseGpsOffer(); _go(c,38,replace:true); return; }
    final ok = d.unresolved
        ? await d.retry()
        : accept ? await d.accept() : await d.reject(_rejectReason!);
    if (!_currentRoute(c)) return;
    if (ok) {
      _releaseGpsOffer();
      _rejectReason = null;
      if(d.error!=null)_notice(c,d.error!);
      final next=_captainTripScreen();
      if(next!=null&&next!=1&&d.releaseTerminal()==false) {
        _duty?.invalidate();
        _go(c,next,replace:true);
      } else {
        d.releaseTerminal();
        _duty?.invalidate();
        if(accept&&next==null)_go(c,38,replace:true);
        else Navigator.of(c).pushNamedAndRemoveUntil('/screen/1',(r)=>false);
      }
    } else if (d.offer == null && !d.unresolved) {
      _releaseGpsOffer();
      _notice(c,d.error ?? 'العرض غير متاح');
      _go(c,38,replace:true);
    } else {
      _notice(c,d.error ?? 'تعذر تأكيد العملية؛ أعد المحاولة');
    }
  }

  Future<void> _captainTransition(BuildContext c,String action) async {
    final d = _dispatch!;
    if (d.busy) return;
    final code = action == 'start' ? _text('trip-start-input') : null;
    if (action == 'start' && (!d.unresolved||d.needsOriginalStartCode) && !RegExp(r'^[0-9]{6}$').hasMatch(code ?? '')) {
      _notice(c,'أدخل رمز الرحلة المكوّن من ستة أرقام'); return;
    }
    if (d.unresolved && d.pendingKind != action) {
      _notice(c,'تحقق من نتيجة العملية السابقة أولاً'); return;
    }
    final gps=_gps;
    if (gps!=null && action!='cash' && !d.unresolved) {
      if (!await gps.authorize() || !_currentRoute(c)) {
        if (_currentRoute(c)) _notice(c,gps.error ?? 'اسمح بالموقع الدقيق');
        return;
      }
      if (!await gps.ensureFresh() || !_currentRoute(c)) {
        if (_currentRoute(c)) _notice(c,gps.error ?? 'يلزم موقع GPS حديث');
        return;
      }
    }
    final ok = d.unresolved&&!d.needsOriginalStartCode ? await d.retry() : await d.transition(action,code:code);
    if (!_currentRoute(c)) return;
    if (!ok) {
      if (action == 'start' && (!d.unresolved||d.needsOriginalStartCode)) field('trip-start-input').clear();
      _notice(c,d.error ?? 'تعذر تأكيد العملية'); return;
    }
    field('trip-start-input').clear();
    if (action == 'cash' && d.cashConfirmed) {
      final rated=_openRating(c,d.trip);
      d.finishConfirmed();
      _duty?.invalidate();
      _notice(c,d.error??'تم تأكيد استلام الأجرة');
      Navigator.of(c).pushNamedAndRemoveUntil(rated?'/screen/28':'/screen/1',(r)=>false);
    } else {
      if(d.error!=null)_notice(c,d.error!);
      if(d.trip==null&&!d.unresolved){
        _clearTracking();_duty?.invalidate();
        Navigator.of(c).pushNamedAndRemoveUntil('/screen/1',(r)=>false);
        return;
      }
      if(d.releaseTerminal()) {
        _duty?.invalidate();
        if(action=='noShow'){
          _notice(c,'تم إنهاء الرحلة دون رسوم وفق البلاغ المسجل');
          Navigator.of(c).pushNamedAndRemoveUntil('/screen/1',(r)=>false);
        }else _go(c,1,replace:true);
        return;
      }
      final next = _captainTripScreen();
      // A definitive rejected code leaves the user on the original code
      // field, ready for another explicitly confirmed attempt.
      if(action=='start'&&next==4&&d.error!=null)return;
      if (next != null) _go(c,next,replace:true);
    }
  }

  String _dispatchText(String key) {
    final d = _dispatch, o = d?.offer;
    if (key == 'offer-map') return 'خريطة غير حية';
    if (key == 'offer-title') return o == null ? 'العرض غير متاح'
        : d!.expired ? 'انتهت مهلة العرض' : 'طلب جديد';
    if (key == 'offer-unavailable') return 'العرض غير متاح';
    if (o == null) return '—';
    return switch(key) {
      'offer-earnings' => _money(o.estimatedEarnings),
      'offer-description' => '${o.categoryName} • ${(o.pickupDistanceMeters/1000).toStringAsFixed(1)} كم • ${(o.pickupEtaSeconds+59)~/60} دقائق',
      'offer-pickup' => o.pickup.label,
      'offer-destination' => o.destination.label,
      'offer-expiry' => d!.expired ? 'انتهت المهلة' : 'صالح حتى ${o.expiresAt.toLocal().toString().substring(11,19)}',
      _ => '—',
    };
  }

  static String _waitedText(Trip trip) {
    final since = trip.arrivedAt;
    if (since == null || trip.status != 'arrived') return 'مدة الانتظار غير متاحة';
    final minutes = DateTime.now().difference(since).inMinutes;
    return minutes < 1 ? 'وقت الانتظار أقل من دقيقة' : 'وقت الانتظار $minutes د';
  }

  String _captainTripText(String key) {
    final d = _dispatch, trip = d?.trip;
    if (key == 'captain-trip-map') return _gps?.error != null ? 'الموقع غير متاح'
        : _gps?.backgroundNotice ?? 'خريطة غير حية';
    if (key == 'captain-trip-title') return trip == null ? 'الرحلة غير متاحة'
        : d!.error != null ? 'تعذر تحديث الرحلة' : switch(trip.status) {
          'assigned' || 'arriving' => 'اتجه إلى نقطة الالتقاء',
          'arrived' => 'وصلت إلى نقطة الالتقاء',
          'inProgress' => 'اتجه إلى الوجهة',
          'completed' => 'تمت الرحلة بنجاح',
          'cancelled' => 'ألغيت الرحلة','noShow'=>'بلاغ عدم حضور', _ => 'غير متاح',
        };
    if (key == 'captain-trip-commission' || key == 'captain-trip-net') return _insight == null ? 'غير متاح' : _insight!.tripMoney(key, trip?.id);
    if (trip == null) return '—';
    return switch(key) {
      'captain-trip-rider' => trip.rider.displayName,
      'captain-trip-pickup' => trip.pickup.label,
      'captain-trip-destination' => trip.destination.label,
      'captain-trip-eta' => dependencies.enableTripTracking ? (_trackingDistanceEta??'المسار غير متاح') : trip.pickupEtaSeconds == null ? 'وقت الوصول غير متاح' : '${(trip.pickupEtaSeconds!+59)~/60} دقائق',
      'captain-trip-unavailable' => _safetyScreens?.text('safety-call-rider') ?? 'الاتصال غير متاح',
      'captain-trip-wait' => _waitedText(trip),
      'captain-trip-remaining' => _trackingDistanceEta??'المسار غير متاح',
      'captain-trip-fare' => trip.finalFare == null ? '—' : _money(tripDue(trip)),
      'captain-trip-payment' => trip.discount == null ? trip.paymentMethod.label : '${trip.paymentMethod.label} • خصم ${plainNumber(trip.discount!.minorUnits, 2)} على نقلة',
      'captain-trip-measurement' => trip.actualDistanceMeters == null || trip.actualDurationSeconds == null ? '—'
          : '${(trip.actualDistanceMeters!/1000).toStringAsFixed(1)} كم • ${(trip.actualDurationSeconds!+59)~/60} دقائق',
      'captain-trip-state' => switch(trip.status) {
        'assigned' || 'arriving' => 'في الطريق', 'arrived' => 'انتظار',
        'inProgress' => 'رحلة جارية', 'completed' => 'مكتملة', _ => 'غير متاح',
      },
      _ => '—',
    };
  }


  bool _currentRoute(BuildContext context) => context.mounted &&
      !_disposed && ModalRoute.of(context)?.isCurrent == true && !auth.busy;

  int? _riderTripScreen() => switch (_cashBooking?.trip?.status) {
    'searching' => 32,
    'assigned' || 'arriving' => 33,
    'arrived' => 34,
    'inProgress' => 36,
    'completed' => 9,
    'cancelled' || 'noShow' => 50,
    _ => null,
  };

  // One read at a time, only on the original participant journey screens
  // and in the foreground. An overlay or a mutation owns its own UI state.
  TripTrackingController? _tracking;
  Session? _trackingSession;
  Timer? _trackingExpiry;
  int _trackingGeneration=0;
  bool _trackingLoading=false,_trackingPublished=false;
  TripRoute? _displayRoute;
  LocationUpdate? _displayLocation;
  TripMapFrame? _mapFrame;
  void _clearDisplayTracking() {
    _trackingExpiry?.cancel();_trackingPublished=false;
    _displayRoute=null;_displayLocation=null;_mapFrame=null;
  }
  Trip? get _trackingTrip=>role=='rider'?_cashBooking?.trip:_dispatch?.trip;
  bool get _trackingAllowed=>dependencies.enableTripTracking&&_pollForeground&&!auth.busy&&
      ['assigned','arriving','arrived','inProgress'].contains(_trackingTrip?.status)&&
      _trackingTrip?.captainId!=null&&_cashBooking?.unresolved!=true&&
      _cashBooking?.cancellationUnresolved!=true&&_dispatch?.unresolved!=true;
  bool _trackingScreen(int screen)=>role=='rider'?[33,34,36].contains(screen):[3,4,6].contains(screen);
  bool _freshTime(DateTime value) {
    final now=DateTime.now().toUtc(),time=value.toUtc();
    return !time.isAfter(now)&&now.difference(time)<=const Duration(seconds:30);
  }
  TripRoute? get _verifiedRoute {
    final t=_trackingTrip,route=_displayRoute,fix=_displayLocation;
    if(!_trackingPublished||!_trackingAllowed||!identical(_trackingSession,auth.session)||
        t==null||route==null||fix==null||
        route.tripId!=t.id||route.version!=t.version||
        !_freshTime(fix.recordedAt)||!_freshTime(route.route.calculatedAt)||
        !fix.accuracyMeters.isFinite||fix.accuracyMeters<=0||
        route.remainingSeconds<=0||route.remainingDistanceMeters<=0||
        route.remainingSeconds!=route.route.durationSeconds||
        route.remainingDistanceMeters!=route.route.distanceMeters||
        route.route.points.length<2||route.route.points.length>10000)return null;
    return route;
  }
  void _clearTracking() {
    ++_trackingGeneration;_clearDisplayTracking();
    final old=_tracking;_tracking=null;_trackingSession=null;
    if(old!=null){old.removeListener(_changed);old.dispose();}
  }
  Future<void> _loadTracking(BuildContext c,int screen)async {
    if(!_trackingAllowed||!_trackingScreen(screen)||!_currentRoute(c)||_trackingLoading)return;
    if(_cashBooking?.busy==true||_cashBooking?.unresolved==true||
        _cashBooking?.cancellationUnresolved==true||_dispatch?.busy==true||
        _dispatch?.unresolved==true)return;
    final trip=_trackingTrip!,session=auth.session!;
    // Keep a still-authorized fresh frame while a serial refresh is
    // pending. It has its own expiry and is cleared on any failed read.
    if(_verifiedRoute==null)_clearTracking();
    else {
      final old=_tracking;
      _tracking=null;
      old?.dispose();
    }
    final generation=++_trackingGeneration;
    _trackingLoading=true;
    final reader=TripTrackingController(dependencies.sessionApi(session),auth:auth);
    _tracking=reader;_trackingSession=session;
    notifyListeners();
    // Publish only after the current route/session and both responses agree.
    try{
      await reader.load(trip.id);
      if(_disposed||generation!=_trackingGeneration||!_trackingAllowed||
          !identical(session,auth.session)||!_currentRoute(c)||_trackingTrip?.id!=trip.id) {
        if(generation==_trackingGeneration)_clearTracking();
        return;
      }
      _clearDisplayTracking();
      _displayRoute=reader.route;
      _displayLocation=reader.location;
      _trackingPublished=true;
      if(_verifiedRoute!=null) {
        final deadline=reader.location!.recordedAt.add(const Duration(seconds:30));
        final routeDeadline=reader.route!.route.calculatedAt.add(const Duration(seconds:30));
        final until=deadline.isBefore(routeDeadline)?deadline:routeDeadline;
        final published=_displayRoute;
        try {
          _mapFrame=TripMapFrame(tripId:trip.id,version:trip.version,
              points:published!.route.points,captain:_displayLocation!.point,
              target:trip.status=='inProgress'?trip.destination.point:trip.pickup.point,
              expiresAt:until,top:role=='rider'?140:150,bottom:role=='rider'?40:50);
        } on FormatException {
          _clearDisplayTracking();
        }
        _trackingExpiry=Timer(until.difference(DateTime.now().toUtc()),(){
          if(!_disposed&&identical(_displayRoute,published)){
            _clearDisplayTracking();notifyListeners();
          }
        });
      }else{
        _clearTracking();
      }
      notifyListeners();
    }finally{_trackingLoading=false;}
  }
  Widget _trackingMapText(Text original,String label) {
    final route=_verifiedRoute,fix=_displayLocation;
    final child=_replacement(original,label);
    if(route==null||fix==null)return child;
    return Tooltip(message:'موقع الكابتن المؤكد: ${fix.point.latitude.toStringAsFixed(6)}, '
        '${fix.point.longitude.toStringAsFixed(6)}؛ '
        '${(route.remainingDistanceMeters/1000).toStringAsFixed(1)} كم متبقية. الخريطة غير حية.',
        child:child);
  }
  @override
  Widget mapSlot(BuildContext context,String key,Container original) {
    if(key=='control-trip-map-04')return SizedBox(width:original.constraints!.maxWidth,
      height:original.constraints!.maxHeight,child:unavailableTripMap('الخريطة الحية غير متاحة'));
    if(key=='rider-pickup-map-20')return _pickupMapSlot(context,original);
    if(!dependencies.enableGoogleTripMap)return original;
    final screen=int.tryParse(key.split('-').last);
    final frame=_mapFrame;
    // The original map rectangle is the only replacement; all other
    // artwork, controls and hitboxes remain untouched.
    Widget content=unavailableTripMap('الموقع أو المسار غير متاح');
    if(screen!=null&&_trackingScreen(screen)&&_currentRoute(context)&&
        _verifiedRoute!=null&&frame!=null&&frame.fresh&&frame.version==_trackingTrip?.version) {
      content=dependencies.tripMapBuilder?.call(frame)??GoogleTripMap(key:ValueKey(frame.tripId),frame:frame);
    }
    return SizedBox(width:original.constraints!.maxWidth,height:original.constraints!.maxHeight,
        child:content);
  }

  String? get _trackingEta {
    final route=_verifiedRoute;
    return route==null?null:'${(route.remainingSeconds+59)~/60} دقائق';
  }
  String? get _trackingDistanceEta {
    final route=_verifiedRoute;
    return route==null?null:'${(route.remainingDistanceMeters/1000).toStringAsFixed(1)} كم • ${(route.remainingSeconds+59)~/60} دقائق';
  }

  final _pollRoutes=<BuildContext,int>{};
  Timer? _tripPollTimer;
  bool _pollForeground=false,_polling=false;
  int _pollEpoch=0;

  void _scheduleTripPoll({bool immediately=false}) {
    _tripPollTimer?.cancel();_tripPollTimer=null;
    final interval=dependencies.tripPollInterval;
    if(_disposed||!_pollForeground||interval==null||_pollRoutes.isEmpty)return;
    final epoch=_pollEpoch;
    _tripPollTimer=Timer(immediately?Duration.zero:interval,() async {
      try {
        await _pollTrip();
      } finally {
        if(!_disposed&&epoch==_pollEpoch&&_pollForeground) {
          _scheduleTripPoll();
        }
      }
    });
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if(_disposed||dependencies.tripPollInterval==null)return;
    _pollForeground=state==AppLifecycleState.resumed;
    ++_pollEpoch;
    if(!_pollForeground){
      _clearTracking();
      // During the first native permission dialog no map/anchor is
      // visible yet. Do not invalidate the pending authorization reply.
      if(_pickupAnchor!=null||_pickupMoving)_clearPickupMap();
      if(!_disposed)notifyListeners();
    }
    _tripPollTimer?.cancel();_tripPollTimer=null;
    if(!_pollForeground)return;
    // A lifecycle callback can precede restoration of the Navigator's
    // current route. Resolve the route after the first resumed frame.
    final epoch=_pollEpoch;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if(!_disposed&&_pollForeground&&epoch==_pollEpoch) {
        _scheduleTripPoll(immediately:true);
      }
    });
    WidgetsBinding.instance.ensureVisualUpdate();
  }

  Future<void> _pollTrip() async {
    if(_disposed||!_pollForeground||_polling||_recovering||auth.busy)return;
    _pollRoutes.removeWhere((c,_)=>!c.mounted);
    if(_pollRoutes.isEmpty) {
      _tripPollTimer?.cancel();_tripPollTimer=null;return;
    }
    MapEntry<BuildContext,int>? active;
    for(final entry in _pollRoutes.entries) {
      if(_currentRoute(entry.key)){active=entry;break;}
    }
    final session=auth.session;
    if(active==null||session==null)return;
    final c=active.key,screen=active.value,generation=_pollEpoch;
    if(_historyViewing&&screen==_historyDetailScreen)return;
    bool current()=>_pollForeground&&generation==_pollEpoch&&
        _currentRoute(c)&&identical(auth.session,session);
    _polling=true;
    try {
      final rider=_cashBooking,captain=_dispatch;
      if(rider!=null) {
        final trip=rider.trip;
        if(trip==null||rider.busy||rider.unresolved||rider.cancellationUnresolved||rider.recoveryRequired)return;
        bool move() {
          final next=_riderTripScreen();
          // R35 is the original start-code screen for the arrived state.
          if(next!=null&&next!=screen&&!(screen==35&&next==34)&&current()) {
            _go(c,next,replace:true);return true;
          }
          return false;
        }
        if(move())return;
        if(!['completed','cancelled','noShow'].contains(trip.status)||
            (trip.status=='completed'&&trip.paymentStatus=='pending')) {
          final refreshed=await rider.refresh();
          if(current()) {
            if(refreshed&&!move())await _loadTracking(c,screen);
            else if(!refreshed){_clearTracking();notifyListeners();}
          }
        }
      } else if(captain!=null) {
        if((captain.trip==null&&!captain.assignmentReconciliationRequired)||captain.busy||captain.unresolved||captain.recoveryRequired)return;
        bool move() {
          if(!current())return false;
          final trip=captain.trip;
          if(trip==null)return false;
          if(['cancelled','noShow'].contains(trip.status)||(trip.status=='completed'&&trip.paymentStatus!='pending')) {
            if(!captain.releaseTerminal())return false;
            if(trip.paymentMethod.kind!='cash')_notice(c,'دفع العميل أجرة الرحلة إلكترونيًا. لا تستلم منه نقدًا');
            field('trip-start-input').clear();
            _duty?.invalidate();
            _go(c,1,replace:true);return true;
          }
          final next=_captainTripScreen();
          if(next!=null&&next!=screen&&!(screen==5&&next==4)) {
            _go(c,next,replace:true);return true;
          }
          return false;
        }
        if(move())return;
        final refreshed=await captain.refreshTrip();
        if(current()) {
          if(refreshed&&captain.trip==null){
            _clearTracking();_duty?.invalidate();
            field('trip-start-input').clear();
            _notice(c,captain.error??'تم تحديث الرحلات المسندة');
            Navigator.of(c).pushNamedAndRemoveUntil('/screen/1',(r)=>false);
          }else if(refreshed&&!move())await _loadTracking(c,screen);
          else if(!refreshed){_clearTracking();notifyListeners();}
        }
      }
    } finally {_polling=false;}
  }

  Future<void> _refreshTrip(BuildContext context, int screen) async {
    final controller = _cashBooking;
    if (controller == null || controller.busy || !_currentRoute(context)) return;
    if (await controller.refresh() && _currentRoute(context)) {
      final next = _riderTripScreen();
      if (next != null && next != screen && !(screen==35&&next==34)) _go(context, next, replace: true);
      else await _loadTracking(context,screen);
    } else if (_currentRoute(context)) {
      _clearTracking();notifyListeners();
      _notice(context, controller.error ?? 'تعذر تحديث الرحلة');
    }
  }

  Future<void> _loadDuty(BuildContext context, int screen) async {
    final duty = _duty;
    if (duty == null || duty.busy) return;
    if (await duty.load() && _currentRoute(context)) {
      final state = duty.data?.availability;
      final entry = switch (state) { 'offline' when screen != 47 => 21, 'online' => 1, 'break' => 43, _ => screen };
      if (entry != screen) { _confirmedDutyEntry = entry; _go(context, entry, replace: true); }
    }
  }

  Future<void> _setDuty(BuildContext context, bool online) => _changeDuty(context, online, (duty) => duty.setOnline(online), online ? 1 : 21);

  static const _breakLengths = [10, 15, 30, 45, 60, 90, 120];
  int _breakMinutes = 15;
  bool _breakAutomatic = false;
  Timer? _breakTimer;

  /// An automatic return needs the captain's location, as any work does; a manual one does not.
  Future<void> _startBreak(BuildContext c) async {
    await _changeDuty(c, _breakAutomatic, (duty) => duty.startBreak(Duration(minutes: _breakMinutes), automatic: _breakAutomatic), 43);
    if (c.mounted && _currentRoute(c) && _duty?.data == null) await _loadDuty(c, 47);
  }

  /// While the break screen is in front, notices that the break ended or the server resumed work.
  void _watchBreak(BuildContext c) {
    _breakTimer?.cancel();
    _breakTimer = Timer.periodic(const Duration(seconds: 15), (timer) {
      if (!c.mounted) { timer.cancel(); return; }
      if (!_currentRoute(c) || _dutyChanging) return;
      final until = _duty?.data?.breakUntil;
      if (until == null || !until.isAfter(DateTime.now())) unawaited(_loadDuty(c, 43));
    });
  }

  String _breakText(String key) {
    if (key == 'break-minutes') return '$_breakMinutes دقيقة';
    if (key == 'break-resume') return _breakAutomatic ? 'تلقائي' : 'يدوي';
    final data = _duty?.data, until = data?.breakUntil;
    if (data == null) return _duty?.busy == true ? 'جارٍ التحقق من حالتك' : 'تعذر التحقق من حالة الاستراحة';
    if (until == null) return 'أنت لست في استراحة الآن';
    final automatic = data.resumeMode == 'automatic';
    if (!until.isAfter(DateTime.now())) return automatic ? 'انتهت المدة، جارٍ إعادتك لاستقبال الطلبات.' : 'انتهت المدة. اضغط استئناف العمل لاستقبال الطلبات.';
    return 'استقبال الطلبات متوقف حتى ${_clock(until)}، ${automatic ? 'ثم تعود للعمل تلقائيًا.' : 'ثم اضغط استئناف العمل.'}';
  }

  Future<void> _changeDuty(BuildContext context, bool online, Future<bool> Function(CaptainDutyController) change, int entry) async {
    final duty = _duty;
    if (duty == null || duty.busy || _dutyChanging) return;
    if(dependencies.enableTripRecovery && !await _recoverTrip(context))return;
    _dutyChanging=true;
    final gps=_gps;
    try {
      if (gps!=null) {
        if (online && (!await gps.authorize() || !_currentRoute(context))) {
          if (_currentRoute(context)) _notice(context,gps.error ?? 'اسمح بالموقع الدقيق');
          return;
        }
        _gpsOfferHeld=false;
        await gps.hold();
      }
      // GPS heartbeats change the server composite duty revision.
      if ((gps!=null || duty.data == null) && !await duty.load()) {
        if (_currentRoute(context)) _notice(context, duty.error ?? 'تعذر تحميل الحالة');
        return;
      }
      if (!_currentRoute(context)) return;
      if (await change(duty) && _currentRoute(context)) {
        _confirmedDutyEntry = entry;
        _go(context, _confirmedDutyEntry!, replace: true);
      } else if (_currentRoute(context)) {
        _notice(context, duty.error ?? 'تعذر تغيير حالة التوفر');
      }
    } finally {
      _dutyChanging=false;
      _syncGps(); gps?.release();
    }
  }

  String _riderTripText(String key) {
    final booking = _cashBooking;
    final trip = _historyViewing?_history?.selected:booking?.trip;
    if (key == 'trip-map') return 'خريطة غير حية';
    if (key == 'trip-cancel-fee') {
      if (booking?.busy == true) return 'جارٍ التحقق من الرسوم';
      final q = booking?.cancellation;
      if (q == null) return booking?.error ?? 'اختر السبب للتحقق';
      if (booking?.cancellationUnresolved == true) return 'نتيجة الإلغاء قيد التحقق';
      if (!q.canCancel) return 'الإلغاء غير مسموح';
      if (booking?.canConfirmCancellation != true) return 'انتهت صلاحية العرض';
      return _money(q.fee);
    }
    if (key == 'trip-cancel-title') return trip?.status == 'noShow' ? 'بلاغ عدم حضور' : trip?.status == 'cancelled' ? 'ألغيت الرحلة' : 'الإلغاء غير مؤكد';
    if (key == 'trip-cancel-info') return trip?.status == 'noShow' ? 'أُنهي الحجز بناءً على بلاغ؛ دون رسوم' : trip?.status == 'cancelled' ? 'تم إلغاء الحجز وفق نتيجة الخادم' : 'تعذر التحقق من الإلغاء';

    if (key == 'trip-status') {
      if (trip == null) return 'الرحلة غير متاحة';
      if (!_historyViewing&&booking?.error != null) return 'تعذر تحديث الحالة';
      return switch (trip.status) {
        'searching' => 'جاري البحث عن كابتن',
        'assigned' || 'arriving' => 'الكابتن في الطريق',
        'arrived' => 'وصل الكابتن',
        'inProgress' => 'الرحلة جارية',
        'completed' => 'مكتملة',
        'cancelled' => 'ألغيت الرحلة','noShow'=>'بلاغ عدم حضور',
        _ => 'حالة غير متاحة',
      };
    }
    if (key == 'trip-refresh') return 'تحديث الحالة';
    if (key == 'trip-code') return booking?.code?.code ?? '—';
    if (trip == null) return '—';
    final vehicle = trip.vehicle;
    return switch (key) {
      'trip-quote' => '${trip.quote.categoryName} • ${_money(tripDue(trip))}',
      'trip-pickup' => trip.pickup.label,
      'trip-destination' => trip.destination.label,
      'trip-captain' => trip.captain?.displayName ?? '—',
      'trip-vehicle' => vehicle == null ? '—' : '${vehicle.make} ${vehicle.model} • ${vehicle.plate}',
      'trip-pickup-eta' => dependencies.enableTripTracking ? (_trackingEta??'الموقع أو المسار غير متاح') : trip.pickupEtaSeconds == null ? 'وقت الوصول غير متاح' : '${(trip.pickupEtaSeconds! + 59) ~/ 60} دقائق',
      'trip-dropoff-eta' => dependencies.enableTripTracking ? (_trackingEta??'الموقع أو المسار غير متاح') : trip.dropoffEtaSeconds == null ? 'وقت الوصول غير متاح' : '${(trip.dropoffEtaSeconds! + 59) ~/ 60} دقائق',
      'trip-date' => trip.bookedAt.toLocal().toString().split('.').first,
      'trip-total' => _historyViewing&&trip.finalFare==null?'—':_money(tripDue(trip)),
      'trip-info' => _historyViewing?'عرض سجل الرحلة':booking!.error ?? 'حدّث الحالة للتحقق من الرحلة',
      'trip-unavailable-action' => _safetyScreens?.text('safety-trip-row') ?? 'الخدمة غير متاحة',
      _ => '—',
    };
  }

  String _dutyText(String key) {
    final data = _duty?.data;
    return switch (key) {
      'duty-status' => switch (data?.availability) {
        'online' => 'متاح الآن', 'offline' => 'غير متصل',
        'busy' => 'مشغول', 'break' => 'استراحة', _ => 'الحالة غير متاحة',
      },
      'duty-description' => _gps?.error != null ? _gps!.error! : data == null ? 'تعذر التحقق من حالة الكابتن'
          : data.availability == 'online' ? 'أنت متصل' : 'الحالة مؤكدة من الخادم',
      'duty-offers' => _gps!=null && !_gps!.fresh ? 'تحقق من الموقع لاستقبال الطلبات' :
          _dispatch == null ? 'عروض الرحلات غير متاحة بعد' : data?.homeward != null ? 'وضع العودة حتى ${_clock(data!.homeward!.until)}' : 'اضغط للتحقق من العروض',
      'duty-map' => 'خريطة غير حية',
      'duty-earnings' || 'duty-performance' when _insight != null => _insight!.today(key),
      'duty-shift' => _insight?.shiftText() ?? 'غير متاح',
      _ => '—',
    };
  }

  CashEarningsController? _cashEarnings;

  String _cashEarningsText(String key) {
    final controller = _cashEarnings;
    final data = controller?.data;
    if (key == 'earnings-period') {
      if (controller?.busy == true) return 'جارٍ تحميل الأرباح';
      if (data == null) return 'الأرباح غير متاحة';
      final from = CashEarningsController.dayKey(CashEarningsController.yemenTime(data.from));
      final to = CashEarningsController.dayKey(CashEarningsController.yemenTime(
          data.to.subtract(const Duration(microseconds: 1))));
      return '$from — $to';
    }
    if (data == null) return key == 'earnings-net' ? 'غير متاح' : '';
    if (key.startsWith('earnings-day-')) {
      final index = int.tryParse(key.split('-').last);
      final days = controller!.chartDays;
      return index != null && index >= 0 && index < days.length
          ? days[index].day.substring(8) : '';
    }
    return switch (key) {
      'earnings-net' => _money(data.net),
      'earnings-net-change' => data.netChangeBasisPoints == null
          ? 'صافي بعد العمولة' : _change(data.netChangeBasisPoints!),
      'earnings-trips' => data.trips.toString(),
      'earnings-trips-change' => data.tripsChangeBasisPoints == null
          ? 'رحلات محصلة' : _change(data.tripsChangeBasisPoints!),
      'earnings-hours' => '${data.onlineMinutes ~/ 60}:${(data.onlineMinutes % 60).toString().padLeft(2, '0')}',
      'earnings-hours-period' => 'الوقت المرصود',
      'earnings-chart-title' => 'صافي آخر 7 أيام',
      _ => '',
    };
  }

  @override
  double? metric(String key) {
    if (key.startsWith('performance-bar-')) return _insight?.bar(int.parse(key.split('-').last));
    if (!key.startsWith('earnings-bar-')) return null;
    final index = int.tryParse(key.split('-').last);
    return index == null ? null : _cashEarnings?.chartRatio(index);
  }

  WalletReadController? _wallet;
  int get _walletScreen => role == 'rider' ? 7 : 9;
  int get _walletHistoryScreen => role == 'rider' ? 24 : 48;

  String _walletText(String key) {
    final controller = _wallet;
    if (controller == null || !controller.canRead) {
      return key == 'wallet-available' ? 'غير متاح' : '';
    }
    if (key == 'wallet-available') {
      final balance = controller.wallet;
      return balance != null ? _money(balance.available)
          : controller.busy ? 'جارٍ التحميل' : 'غير متاح';
    }
    if (key == 'wallet-status') {
      if (controller.busy) return 'جارٍ التحميل';
      if (controller.wallet == null) return 'تعذر جلب الرصيد';
      return '${controller.wallet!.mode == 'sandbox' ? 'تجريبي • ' : ''}محجوز: ${_money(controller.wallet!.held)}';
    }
    final parts = key.split('-');
    final index = int.tryParse(parts.last);
    if (index == null || index < 0 || index >= 4) return '';
    if (index >= controller.entries.length) {
      if (index == 0 && parts[1] == 'label') {
        return controller.busy ? 'جارٍ التحميل' :
          controller.error != null ? 'تعذر جلب السجل' : 'لا توجد حركات';
      }
      return '';
    }
    final entry = controller.entries[index];
    if (parts[1] == 'amount') {
      return '${entry.direction == 'credit' ? '+' : '−'} ${_money(entry.amount)}';
    }
    return switch (entry.kind) {
      'funding' => 'شحن مؤكد',
      'transfer' => 'تحويل الرصيد',
      'hold' => 'حجز الرصيد',
      'release' => 'فك حجز الرصيد',
      'payment' => 'دفع رحلة',
      'earning' => 'أرباح رحلة',
      'refund' => 'استرداد',
      _ => '',
    };
  }

  NoticeInboxController? _inbox;
  NoticeInboxSlots? _inboxSlots;
  VehicleCategoryController? _categories;
  Session? _readSession;
  int _noticeOffset = 0;
  int _categoryGeneration = 0;
  bool _categoryComplete = false;
  bool _categoryLoading = false;

  int get _inboxScreen => role == 'rider' ? 58 : 19;
  bool get _readSessionCurrent => !_disposed && !auth.busy && !auth.restoring &&
      _readSession != null && identical(auth.session, _readSession) &&
      _readSession!.role == role &&
      _readSession!.expiresAt.isAfter(DateTime.now().toUtc());

  void _syncReadSessions() {
    if (_disposed) return;
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (identical(next, _readSession)) return;
    _fields['rating-comment']?.clear();
    _lists?.clear();
    _readSession = next;
    _noticeOffset = 0;
    ++_categoryGeneration;
    _categoryComplete = false;
    _categoryLoading = false;
    // Cancel old stream subscription before admitting the completed snapshot.
    _inbox?.suspendSession();
    _categories?.suspendSession();
    if (next != null && next.role == role && next.expiresAt.isAfter(DateTime.now().toUtc())) {
      _inbox?.resumeSession(next);
      _categories?.resumeSession(next);
    }
  }

  void _resetCategories() {
    ++_categoryGeneration;
    _categoryComplete = false;
    _categoryLoading = false;
    _categories?.reset();
  }

  Future<void> _loadCategories() async {
    final controller = _categories;
    if (controller == null) return;
    _resetCategories();
    if (!_readSessionCurrent || !controller.canList) return;
    final generation = _categoryGeneration;
    _categoryLoading = true;
    notifyListeners();
    try {
      await controller.load();
      // The original rows identify explicit category IDs, not ordering.
      // Inspect every page before publishing; fail closed on a bounded result.
      for (var pages = 1; controller.hasMore && pages < 20; pages++) {
        if (!_readSessionCurrent || generation != _categoryGeneration) return;
        await controller.load(more: true);
      }
      if (!_readSessionCurrent || generation != _categoryGeneration) return;
      _categoryComplete = controller.loaded && controller.error == null && !controller.hasMore;
    } finally {
      if (!_disposed && generation == _categoryGeneration) {
        _categoryLoading = false;
        notifyListeners();
      }
    }
  }

  VehicleCategory? _categoryAt(int index) {
    final scope = dependencies.controlPricingScope;
    final controller = _categories;
    if (!_readSessionCurrent || !_categoryComplete || _categoryLoading ||
        scope == null || !scope.valid || controller == null || !controller.canList ||
        controller.busy || controller.error != null || index < 0 || index > 2) return null;
    final id = scope.categoryIds[index];
    return controller.items.where((x) => x.id.toLowerCase() == id).firstOrNull;
  }

  FleetSummaryController? _fleetSummary;
  SafetyDesk? _safety;
  SafetyScreens? _safetyScreens;
  NavigatorState? _navigator;
  /// A new report is announced over any screen until someone answers it.
  void _safetyAlert(Incident incident) {
    final navigator = _navigator;
    if (navigator == null || !navigator.mounted) return;
    final messenger = ScaffoldMessenger.of(navigator.context);
    HapticFeedback.vibrate();
    messenger..clearMaterialBanners()..showMaterialBanner(MaterialBanner(
      content: Text('${incidentCategories[incident.category] ?? 'بلاغ جديد'} • ${incident.referenceNumber}'),
      leading: const Icon(Icons.warning_amber_rounded), actions: [
        TextButton(onPressed: messenger.clearMaterialBanners, child: const Text('لاحقًا')),
        TextButton(key: const ValueKey('safety-alert-open'), child: const Text('فتح البلاغ'), onPressed: () async {
          messenger.clearMaterialBanners();
          if (await _safety!.open(incident.id) && navigator.mounted) {
            navigator.pushNamed('/screen/21');
          } else {
            messenger.showSnackBar(SnackBar(content: Text(_safety!.error ?? 'تعذر فتح البلاغ')));
          }
        }),
      ]));
  }
  CategoryEditController? _categoryEdit;
  bool _categoryEnabled = true;

  void _fillCategory() {
    final shown = _categoryEdit?.shown;
    field('category-name').text = shown?.name ?? '';
    field('category-seats').text = shown == null ? '' : '${shown.seats}';
    field('category-requirements').text = shown?.vehicleRequirements ?? '';
    _categoryEnabled = shown?.enabled ?? true;
  }

  Widget _categoryValue(String key, Text original) {
    final edit = _categoryEdit;
    if (edit?.mode != ProposalMode.edit || !const ['category-name', 'category-seats', 'category-requirements'].contains(key)) {
      return _replacement(original, _categoryText(key));
    }
    return _input(key, original, enabled: !edit!.busy, length: key == 'category-name' ? 120 : key == 'category-seats' ? 2 : 2000,
        keyboard: key == 'category-seats' ? TextInputType.number : null, hint: key == 'category-requirements' ? 'دون متطلبات إضافية' : null);
  }

  /// Screen 59: propose a category change, or decide on a colleague's proposal.
  Future<bool> _activateCategory(BuildContext c, ScreenAction action) async {
    final edit = _categoryEdit!, item = edit.item;
    if (edit.busy) return true;
    if (item == null) { _notice(c, 'ارجع إلى إدارة المركبات وحدّثها'); return true; }
    if (action.id == 'control-59-status') {
      if (edit.mode != ProposalMode.edit) return true;
      final enabled = await chooseFrom(c, 'حالة الخدمة', const [(true, 'مفعلة'), (false, 'متوقفة')]);
      if (enabled != null && identical(edit.item, item)) { _categoryEnabled = enabled; notifyListeners(); }
      return true;
    }
    final current = categoryInput(item);
    switch (edit.mode) {
      case ProposalMode.unavailable: _notice(c, 'ليست لديك صلاحية تعديل الفئات');
      case ProposalMode.waiting:
        _notice(c, 'أرسلتَ هذا التعديل، ويعتمده مدير آخر قبل ${pricingDay(item.pendingChange!.expiresAt)}');
      case ProposalMode.review:
        final change = item.pendingChange!;
        final answer = await confirmChange(c, 'اعتماد تعديل ${item.name}', [
          if (change.requesterName case final name?) 'اقترحه: $name',
          ...categoryDifferences(current, change.input),
          if (change.vehiclesToReview > 0) 'يتوقف ${change.vehiclesToReview} من المركبات المعتمدة حتى تُراجع من جديد',
        ], const [('approve', 'اعتماد التعديل'), ('counter', 'اقتراح قيم أخرى')]);
        if (answer == null || !_currentRoute(c) || !identical(edit.item, item)) return true;
        if (answer == 'counter') { edit.counter(); _fillCategory(); notifyListeners(); return true; }
        final done = await edit.approve();
        if (!_currentRoute(c)) return true;
        if (!done) { _notice(c, edit.error ?? 'تعذر اعتماد التعديل'); return true; }
        _backToCategories(c);
        _go(c, 49);
      case ProposalMode.edit:
        final name = _text('category-name'), seats = scaledNumber('${field('category-seats').text}.0', 1), needs = _text('category-requirements');
        if (name.isEmpty || seats == null || seats < 10) { _notice(c, 'أدخل اسم الفئة وعدد الركاب'); return true; }
        final input = VehicleCategoryInput(name: name, seats: seats ~/ 10, enabled: _categoryEnabled, vehicleRequirements: needs.isEmpty ? null : needs);
        final lines = categoryDifferences(current, input);
        if (lines.isEmpty) { _notice(c, 'لم تتغير أي قيمة'); return true; }
        final answer = await confirmChange(c, 'مراجعة تعديل ${item.name}', [...lines,
          if (input.vehicleRequirements != current.vehicleRequirements) 'تغيير المتطلبات يوقف كل مركبات الفئة حتى تُراجع من جديد'
          else if (input.seats > current.seats) 'تتوقف المركبات التي تقل مقاعدها عن ${input.seats}',
          'يسري فور اعتماد مدير آخر',
        ], const [('send', 'إرسال للاعتماد')]);
        if (answer == null || !_currentRoute(c) || !identical(edit.item, item)) return true;
        final done = await edit.propose(input);
        if (!_currentRoute(c)) return true;
        _notice(c, done ? 'أُرسل التعديل، ولن يسري قبل أن يعتمده مدير آخر' : edit.error ?? 'تعذر إرسال التعديل');
        if (done) _backToCategories(c);
    }
    return true;
  }

  void _backToCategories(BuildContext c) {
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/11');
    unawaited(_loadCategories());
    unawaited(_fleetSummary?.loadVehicles());
  }

  String _categoryText(String key) {
    final edit = _categoryEdit;
    if (key == 'category-save') {
      if (edit?.busy == true) return 'جارٍ الإرسال';
      return switch (edit?.mode) {
        ProposalMode.edit => 'حفظ الفئة',
        ProposalMode.waiting => 'بانتظار اعتماد مدير آخر',
        ProposalMode.review => 'مراجعة الاقتراح',
        _ => 'التعديل غير متاح',
      };
    }
    if (key == 'category-expired-count' || key.startsWith('category-count-')) {
      final summary = _fleetSummary?.vehicles;
      if (summary == null) return 'العدد غير متاح';
      if (key == 'category-expired-count') return '${summary.expiredDocumentVehicles} مركبة';
      final category = _categoryAt(int.parse(key.split('-').last));
      final row = category == null ? null : summary.categories.where((x) => x.categoryId.toLowerCase() == category.id.toLowerCase()).firstOrNull;
      return row == null ? 'العدد غير متاح' : '${row.vehicleCount} مركبة';
    }
    if (key.startsWith('category-name-')) {
      final i = int.parse(key.split('-').last);
      if (_categoryLoading) return 'جارٍ التحميل';
      return _categoryAt(i)?.name ?? 'غير متاح';
    }
    final item = edit?.shown;
    if (item == null) return 'غير متاح';
    return switch (key) {
      'category-name' => item.name,
      'category-seats' => item.seats.toString(),
      'category-status' => (edit!.mode == ProposalMode.edit ? _categoryEnabled : item.enabled) ? 'مفعلة' : 'متوقفة',
      'category-requirements' => item.vehicleRequirements ?? 'غير محددة',
      _ => '—',
    };
  }

  ControlPricingController? _controlPricing;
  static const _pricingLabels = ['اقتصادي', 'تاكسي', 'عائلي'];

  PricingEditController? _pricingEdit;
  DateTime? _commissionStart;
  // Exact value slots of original 30: label, unit decimals, reader.
  static const _pricingFields = <String, (String, int, int)>{
    'control-pricing-detail-base': ('سعر البداية', 2, 0), 'control-pricing-detail-km': ('سعر الكيلومتر', 2, 1),
    'control-pricing-detail-minute': ('سعر الدقيقة', 2, 2), 'control-pricing-detail-minimum': ('الحد الأدنى', 2, 3),
    'control-pricing-detail-peak': ('معامل الذروة', 4, 4), 'control-commission-rate': ('نسبة العمولة', 2, 5),
  };
  List<int> _pricingValues(PricingRuleInput v) => [v.baseFare.minorUnits, v.perKm.minorUnits, v.perMinute.minorUnits,
    v.minimumFare.minorUnits, v.peakMultiplierBasisPoints, v.commissionBasisPoints];

  void _fillPricing() {
    final shown = _pricingEdit?.shown;
    for (final e in _pricingFields.entries) {
      field(e.key).text = shown == null ? '' : plainNumber(_pricingValues(shown)[e.value.$3], e.value.$2);
    }
    _commissionStart = null;
  }

  bool _beginPricing(int index) {
    final rule = _controlPricing?.latestAt(index);
    if (rule == null) return false;
    _pricingIndex = index;
    _pricingEdit!.begin(rule);
    _fillPricing();
    return true;
  }
  int _pricingIndex = 0;

  Widget _pricingValue(String key, Text original) {
    final spec = _pricingFields[key];
    if (spec == null) return _replacement(original, _controlPricingText(key));
    final edit = _pricingEdit, shown = edit?.shown;
    if (shown == null) return _replacement(original, '—');
    if (edit!.mode == ProposalMode.edit) {
      return _input(key, original, length: 12, enabled: !edit.busy, keyboard: const TextInputType.numberWithOptions(decimal: true));
    }
    final value = _pricingValues(shown)[spec.$3];
    return _replacement(original, spec.$2 == 4 ? _pricingMultiplier(value) : spec.$3 == 5 ? '${plainNumber(value, 2)}%'
        : _money(Money(minorUnits: value, currency: 'YER')));
  }

  void _openZonePrices(BuildContext c, String zoneId) {
    _controlPricing?.showZone(zoneId);
    _go(c, 13);
  }

  String _controlPricingText(String key) {
    final pricing = _controlPricing;
    if (key == 'control-pricing-title') {
      final zone = pricing?.shownZone, name = _zones?.desk.entries?.where((e) => e.zone?.id == zone).firstOrNull?.zone?.name;
      return zone == null || name == null ? 'قواعد التسعير' : 'أسعار $name';
    }
    if (pricing == null || !pricing.canRead) return 'غير متاح';
    if (key == 'control-pricing-save' || key == 'control-commission-review') {
      final edit = _pricingEdit!;
      if (edit.busy) return 'جارٍ الإرسال';
      return switch (edit.mode) {
        ProposalMode.edit => key == 'control-pricing-save' ? 'حفظ قواعد التسعير' : 'مراجعة التعديل',
        ProposalMode.waiting => 'بانتظار اعتماد مدير آخر',
        ProposalMode.review => 'مراجعة الاقتراح',
        ProposalMode.unavailable => 'التعديل غير متاح',
      };
    }
    if (pricing.busy) return 'جارٍ التحميل';
    if (pricing.error != null) return 'تعذر التحميل';
    if (key.startsWith('control-pricing-base-')) {
      final index = int.parse(key.split('-').last);
      final rule = pricing.ruleAt(index) ?? pricing.latestAt(index);
      if (rule == null) return 'غير متاح';
      if (rule.pendingChange != null) return '${_money(rule.baseFare)} • تعديل بانتظار الاعتماد';
      if (!rule.enabled) return 'متوقف';
      return pricing.ruleAt(index) == null ? '${_money(rule.baseFare)} • يسري ${pricingDay(rule.effectiveFrom)}'
          : 'سعر البداية ${_money(rule.baseFare)}';
    }
    if (const ['control-pricing-waiting', 'control-pricing-peak', 'control-pricing-commission'].contains(key)) {
      final rows = [for (var i = 0; i < 3; i++) pricing.ruleAt(i)];
      if (rows.any((r) => r == null)) return key == 'control-pricing-commission' ? 'تعديل عمولة المنصة' : 'غير متاح';
      String one(Iterable<String> values) => values.toSet().length == 1 ? values.first : 'حسب الفئة';
      return one(rows.map((r) => switch (key) {
        'control-pricing-waiting' => '${_money(r!.waitingPerMinute)} / دقيقة',
        'control-pricing-peak' => _pricingMultiplier(r!.peakMultiplierBasisPoints),
        _ => '${plainNumber(r!.commissionBasisPoints, 2)}% من أجرة الرحلة',
      }));
    }
    final rule = _pricingEdit?.item;
    if (rule == null) return '—';
    final start = _pricingEdit!.mode == ProposalMode.edit ? _commissionStart : _pricingEdit!.shown!.effectiveFrom;
    return switch (key) {
      'control-pricing-category' || 'control-commission-category' => _pricingLabels[_pricingIndex],
      'control-commission-city' => rule.zoneName ?? 'نطاق الخدمة',
      'control-commission-start' => start == null ? 'اختر تاريخاً' : pricingDay(start),
      _ => '—',
    };
  }

  Future<DateTime?> _choosePricingStart(BuildContext c) {
    final now = DateTime.now(), earliest = _pricingEdit!.item!.effectiveFrom;
    return chooseFrom(c, 'بداية السريان', [
      for (final (days, label) in const [(1, 'غدًا'), (2, 'بعد يومين'), (3, 'بعد 3 أيام'), (7, 'بعد أسبوع'), (14, 'بعد أسبوعين'), (30, 'بعد 30 يومًا')])
        if (!pricingStart(now, days).isBefore(earliest)) (pricingStart(now, days), '$label • ${pricingDay(pricingStart(now, days))}'),
    ]);
  }

  /// Screens 30 and 58: propose a change, or decide on a colleague's proposal.
  Future<bool> _activatePricing(BuildContext c, int screen, ScreenAction action) async {
    final edit = _pricingEdit!, rule = edit.item;
    if (edit.busy) return true;
    if (rule == null) { _notice(c, 'ارجع إلى قواعد التسعير وحدّثها'); return true; }
    if (action.id == 'control-58-category') {
      final index = await chooseFrom(c, 'الفئة', [for (var i = 0; i < 3; i++) if (_controlPricing?.latestAt(i) != null) (i, _pricingLabels[i])]);
      if (index != null && _currentRoute(c)) { _beginPricing(index); notifyListeners(); }
      return true;
    }
    if (action.id == 'control-58-start') {
      if (edit.mode != ProposalMode.edit) return true;
      final start = await _choosePricingStart(c);
      if (start != null && identical(edit.item, rule)) { _commissionStart = start; notifyListeners(); }
      return true;
    }
    final current = pricingInput(rule);
    switch (edit.mode) {
      case ProposalMode.unavailable: _notice(c, 'ليست لديك صلاحية تعديل التسعير');
      case ProposalMode.waiting:
        _notice(c, 'أرسلتَ هذا التعديل، ويعتمده مدير آخر قبل ${pricingDay(rule.pendingChange!.expiresAt)}');
      case ProposalMode.review:
        final change = rule.pendingChange!;
        final answer = await confirmChange(c, 'اعتماد تعديل ${_pricingLabels[_pricingIndex]}', [
          if (change.requesterName case final name?) 'اقترحه: $name',
          ...pricingDifferences(current, change.input), 'يسري من ${pricingDay(change.input.effectiveFrom)}',
        ], const [('approve', 'اعتماد التعديل'), ('counter', 'اقتراح قيم أخرى')]);
        if (answer == null || !_currentRoute(c) || !identical(edit.item, rule)) return true;
        if (answer == 'counter') { edit.counter(); _fillPricing(); notifyListeners(); return true; }
        final done = await edit.approve();
        if (!_currentRoute(c)) return true;
        if (!done) { _notice(c, edit.error ?? 'تعذر اعتماد التعديل'); return true; }
        _backToPricing(c);
        _go(c, 49);
      case ProposalMode.edit:
        final values = _pricingValues(current);
        for (final e in _pricingFields.entries) {
          if ((e.key == 'control-commission-rate') != (screen == 58)) continue;
          final value = scaledNumber(field(e.key).text, e.value.$2);
          if (value == null || screen == 58 && value > 10000 || e.value.$3 == 4 && (value < 10000 || value > 100000)) {
            _notice(c, '${e.value.$1}: ${screen == 58 ? 'أدخل نسبة من 0 إلى 100' : e.value.$3 == 4 ? 'أدخل رقمًا من 1 إلى 10' : 'أدخل رقمًا صحيحًا'}');
            return true;
          }
          values[e.value.$3] = value;
        }
        Money money(int units) => Money(minorUnits: units, currency: 'YER');
        PricingRuleInput next(DateTime start) => PricingRuleInput(baseFare: money(values[0]), perKm: money(values[1]), perMinute: money(values[2]),
          minimumFare: money(values[3]), waitingPerMinute: current.waitingPerMinute, peakMultiplierBasisPoints: values[4],
          commissionBasisPoints: values[5], effectiveFrom: start, enabled: current.enabled);
        if (pricingDifferences(current, next(current.effectiveFrom)).isEmpty) { _notice(c, 'لم تتغير أي قيمة'); return true; }
        if (screen == 58 && _commissionStart == null) { _notice(c, 'اختر تاريخ التفعيل'); return true; }
        await _proposePricing(c, rule, next, screen == 58 ? _commissionStart : null);
    }
    return true;
  }

  Future<void> _proposePricing(BuildContext c, PricingRule rule, PricingRuleInput Function(DateTime) next, DateTime? chosen) async {
    final edit = _pricingEdit!, start = chosen ?? await _choosePricingStart(c);
    if (start == null || !_currentRoute(c) || !identical(edit.item, rule)) return;
    final input = next(start);
    final answer = await confirmChange(c, 'مراجعة تعديل ${_pricingLabels[_pricingIndex]}', [
      ...pricingDifferences(pricingInput(rule), input), 'يسري من ${pricingDay(start)} بعد اعتماد مدير آخر',
    ], const [('send', 'إرسال للاعتماد')]);
    if (answer == null || !_currentRoute(c) || !identical(edit.item, rule)) return;
    final done = await edit.propose(input);
    if (!_currentRoute(c)) return;
    _notice(c, done ? 'أُرسل التعديل، ولن يسري قبل أن يعتمده مدير آخر' : edit.error ?? 'تعذر إرسال التعديل');
    if (done) _backToPricing(c);
  }

  /// Original 30 has no waiting price field, so the row on 13 asks for it directly.
  Future<void> _editWaitingPrice(BuildContext c) async {
    final index = await chooseFrom(c, 'سعر الانتظار لفئة', [for (var i = 0; i < 3; i++)
      if (_controlPricing?.latestAt(i) case final rule?) (i, '${_pricingLabels[i]} • ${_money(rule.waitingPerMinute)} / دقيقة')]);
    if (index == null || !_currentRoute(c) || !_beginPricing(index)) return;
    final edit = _pricingEdit!, rule = edit.item;
    // A waiting proposal is decided on the full pricing screen.
    if (rule == null || edit.mode != ProposalMode.edit) { _go(c, 30); return; }
    final text = await askForValue(c, 'سعر دقيقة الانتظار (ر.ي)', plainNumber(rule.waitingPerMinute.minorUnits, 2));
    if (text == null || !_currentRoute(c) || !identical(edit.item, rule)) return;
    final value = scaledNumber(text, 2), v = pricingInput(rule);
    if (value == null || value == v.waitingPerMinute.minorUnits) {
      _notice(c, value == null ? 'أدخل رقمًا صحيحًا' : 'لم تتغير أي قيمة');
      return;
    }
    await _proposePricing(c, rule, (start) => PricingRuleInput(baseFare: v.baseFare, perKm: v.perKm, perMinute: v.perMinute,
      minimumFare: v.minimumFare, waitingPerMinute: Money(minorUnits: value, currency: 'YER'), peakMultiplierBasisPoints: v.peakMultiplierBasisPoints,
      commissionBasisPoints: v.commissionBasisPoints, effectiveFrom: start, enabled: v.enabled), null);
  }

  void _backToPricing(BuildContext c) {
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/13');
    unawaited(_controlPricing!.load());
  }

  String _pricingMultiplier(int basisPoints) =>
      (basisPoints / 10000).toStringAsFixed(4).replaceFirst(RegExp(r'0+$'), '').replaceFirst(RegExp(r'\.$'), '');

  ReportingController? _reporting;
  Session? _reportSession;
  int? _reportScreen;

  void _syncReportSession() {
    if (_disposed) return;
    final session = auth.busy ? null : auth.session;
    if (!identical(_reportSession, session)) {
      _reportSession = session;
      _reporting?.bindSession(session);
      _reportDays = 30;
      _reportCity = null;
      _openReport = null;
      _exportKind = null;
      _exportedAs = null;
      _format = null;
    }
  }

  bool get _dashboardAllowed => _reporting != null && !auth.busy &&
    auth.session?.role == 'control' &&
    (auth.session?.permissions.contains('adm-01.getDashboard') ?? false);

  Future<void> _loadDashboard(BuildContext c) async {
    if (!_dashboardAllowed || !c.mounted || ModalRoute.of(c)?.settings.name != '/screen/1') return;
    _reportScreen = 1;
    final reporting = _reporting!;
    await reporting.loadDashboard();
    if (c.mounted && ModalRoute.of(c)?.isCurrent == true && _dashboardAllowed) {
      final error = reporting.overviewError('getDashboard');
      if (error != null) _notice(c, error);
    }
  }

  String _money(Money amount) {
    if (amount.currency != 'YER') return '—';
    final units = amount.minorUnits;
    final sign = units < 0 ? '-' : '';
    final absolute = units.abs();
    return '$sign${absolute ~/ 100}.${(absolute % 100).toString().padLeft(2, '0')} ر.ي';
  }

  String _change(int basisPoints) {
    final value = basisPoints / 100;
    return '${value > 0 ? '+' : ''}${value.toStringAsFixed(2)}%';
  }

  // These exact existing text slots belong to control-01. Preserve original
  // geometry/typography and do not infer a count or render static samples.
  String? _dashboardText(String? slot) {
    if (!_dashboardAllowed) return null;
    final d = _reporting?.dashboard;
    if (slot == 'صنعاء • التحديث الآن') {
      if (_reporting!.overviewBusy('getDashboard')) return 'جارٍ تحميل البيانات';
      if (d == null) return 'اضغط للتحديث';
      final local = d.generatedAt.toLocal();
      return '${d.cityName} • ${local.hour.toString().padLeft(2, '0')}:${local.minute.toString().padLeft(2, '0')}';
    }
    if (d == null) return null;
    String change(int? value) => value == null ? 'لا مقارنة بعد' : _change(value);
    return switch (slot) {
      '1,284' => d.todayTrips.toString(),
      '↑ 14%' => change(d.tripChangeBasisPoints),
      '1.8M' => _money(d.todayRevenue),
      '↑ 9%' => change(d.revenueChangeBasisPoints),
      '386' => d.availableCaptains.toString(),
      'متصل الآن' => 'متاح الآن',
      '24' => d.pendingTrips.toString(),
      'تحتاج متابعة' => 'رحلات معلقة',
      '3 تنبيهات تحتاج إجراء' => '${d.openAlerts} تنبيهات تحتاج إجراء',
      '12 قيد المراجعة' => '${d.pendingCaptainReviews} قيد المراجعة',
      _ => null,
    };
  }

  bool _mayReport(String operation) => _reporting != null && !auth.busy &&
      auth.session?.role == 'control' && auth.session!.permissions.contains('adm-01.$operation');
  int _reportDays = 30;
  City? _reportCity;
  int? _openReport;

  /// The report chosen for a file, whether 36 makes a file or shows figures,
  /// and the choices the current file was asked for with.
  String? _exportKind;
  /// 'csv' or 'pdf'; null shows the report on the screen.
  String? _format;
  bool get _toFile => _format != null;
  (String, int, String?, String)? _exportedAs;
  bool _exporting = false;
  bool get _canExport => _mayReport('createExport') && _mayReport('getExport') &&
      dependencies.saveFile != null && _reporting?.artifactTransport != null;

  /// Asks the server for the file and waits for it, as long as 36 stays open.
  Future<void> _exportReport(BuildContext c) async {
    final kind = _exportKind, reporting = _reporting!;
    if (kind == null || _exporting) return;
    final wanted = (kind, _reportDays, _reportCity?.id, _format!);
    final session = auth.session;
    _exporting = true;
    _changed();
    try {
      final waiting = const {'queued', 'running'}.contains(reporting.exportStatus);
      if (_exportedAs == wanted && reporting.canRetryExport) {
        await reporting.retryExport();
      } else if (_exportedAs != wanted || !waiting) {
        final now = DateTime.now().toUtc();
        reporting.selectForExport(ReportRequest(kind: kind, from: now.subtract(Duration(days: _reportDays)), to: now, cityId: _reportCity?.id));
        _exportedAs = wanted;
        await reporting.createExport(_format!);
      }
      for (var i = 0; i < 30 && reporting.exportError == null && const {'queued', 'running'}.contains(reporting.exportStatus); i++) {
        await Future<void>.delayed(dependencies.documentScanInterval);
        if (!_currentRoute(c) || !identical(session, auth.session)) return;
        await reporting.refreshExport();
      }
    } finally {
      _exporting = false;
      _changed();
    }
    if (!_currentRoute(c)) return;
    if (reporting.exportReady) {
      _go(c, 53, replace: true);
    } else if (reporting.exportStatus == 'failed') {
      _go(c, 52, replace: true);
    } else {
      _notice(c, reporting.exportError ?? (reporting.exportStatus == null ? 'تعذر إنشاء الملف. أعد المحاولة.' : 'ما زال الملف قيد الإنشاء. اضغط الزر للمتابعة.'));
    }
  }

  Future<void> _openExport(BuildContext c) async {
    final reporting = _reporting!;
    final file = await reporting.downloadExport();
    if (!_currentRoute(c)) return;
    if (file == null) {
      _notice(c, reporting.exportError ?? 'انتهت صلاحية الملف. صدّر التقرير من جديد.');
      return;
    }
    final saved = await dependencies.saveFile!('nuqla-${_exportKind ?? 'report'}-${file.fileName}', file.contentType, file.bytes);
    if (!saved && _currentRoute(c)) _notice(c, 'تعذر فتح الملف على هذا الجهاز');
  }

  /// The last seven days: every trip booked that day, on either chart screen.
  List<(DateTime, int)> _chartDays(int? screen) {
    if (screen == 1) {
      return _dashboardAllowed ? [for (final d in _reporting?.dashboard?.daily ?? const <DailyEarnings>[]) (DateTime.parse(d.day), d.trips)] : const [];
    }
    return _mayReport('getAnalyticsSummary')
        ? [for (final m in _reporting?.analytics?.daily ?? const <Metric>[]) (DateTime.parse(m.key), m.value.toInt())] : const [];
  }

  Widget _reportValue(String key, Text original) {
    if (key.startsWith('chart-day-')) {
      return ReportChartDay(index: int.parse(key.split('-').last), days: _chartDays(_reportScreen), label: original);
    }
    if (key == 'chart-title') {
      return _replacement(original, _chartDays(27).isEmpty ? 'الأداء — غير متاح' : 'رحلات آخر 7 أيام');
    }
    if (key.startsWith('report-filter-')) {
      final shown = _replacement(original, switch (key) {
        'report-filter-period' => reportPeriods[_reportDays]!,
        'report-filter-city' => _reportCity?.name ?? 'كل المدن المتاحة لك',
        'report-filter-category' => 'كل الأنواع',
        'report-filter-formats' => 'PDF • CSV',
        'report-filter-format' => _format?.toUpperCase() ?? 'عرض على الشاشة',
        _ => _exporting ? 'جارٍ إنشاء الملف…' : _toFile ? 'تصدير ${reportNames[_exportKind]?.split(' ').last ?? 'التقرير'}' : 'عرض التقرير',
      });
      // The original button text box is only as wide as its sample text.
      return key == 'report-filter-submit' ? FittedBox(fit: BoxFit.scaleDown, child: shown) : shown;
    }
    if (key == 'report-scope') {
      return _replacement(original, '${reportPeriods[_reportDays]!} • ${_reportCity?.name ?? 'كل المدن المتاحة لك'}');
    }
    final busy = _reporting != null && (key.startsWith('analytics-') ? _reporting!.overviewBusy('getAnalyticsSummary') : _reporting!.detailBusy);
    return _replacement(original, _reporting == null ? '—' : reportText(key, _reporting!, _money) ?? (busy ? '…' : '—'));
  }

  Future<void> _loadReport(BuildContext c, int screen) async {
    final kind = reportKinds[screen]!;
    _openReport = screen;
    final now = DateTime.now().toUtc();
    await _reporting!.open(ReportRequest(kind: kind, from: now.subtract(Duration(days: _reportDays)), to: now, cityId: _reportCity?.id));
    if (_currentRoute(c) && _reporting!.detailError != null) _notice(c, _reporting!.detailError!);
  }

  Future<void> _loadForecast(BuildContext c) async {
    if (!_mayReport('getDemandForecast')) return;
    await _reporting!.loadForecast();
    final error = _reporting!.overviewError('getDemandForecast');
    if (error != null && _currentRoute(c)) _notice(c, error);
  }

  static const _forecastLevels = {'high': 'طلب مرتفع', 'balanced': 'طلب متوسط', 'low': 'طلب منخفض'};

  /// Original 29: the three zones that need captains most, then the captains the peak needs.
  Widget _forecastValue(String key, Text original) {
    final f = _mayReport('getDemandForecast') ? _reporting!.forecast : null, number = int.tryParse(key.split('-').last);
    if (key.startsWith('forecast-day-')) {
      return ReportChartDay(index: number!, label: original,
          days: [for (final d in f?.historicalDaily ?? const <DailyEarnings>[]) (DateTime.parse(d.day), d.trips)]);
    }
    final waiting = _reporting?.overviewBusy('getDemandForecast') == true ? 'جارٍ التحميل' : 'غير متاح';
    final order = _forecastLevels.keys.toList();
    final zones = [...?f?.forecastZones]..sort((a, b) {
      final level = order.indexOf(a.demand) - order.indexOf(b.demand);
      return level != 0 ? level : a.peakAt != b.peakAt ? a.peakAt.compareTo(b.peakAt) : a.zoneName.compareTo(b.zoneName);
    });
    final zone = number != null && number < zones.length ? zones[number] : null;
    final board = _reporting?.dashboard;
    return _replacement(original, switch (key) {
      'forecast-scope' => '${f != null && board?.cityId == f.cityId ? '${board!.cityName} • ' : ''}الساعات الـ12 القادمة',
      'forecast-title' => f == null ? 'رحلات آخر 7 أيام — غير متاح' : 'رحلات آخر 7 أيام',
      'forecast-captains' => f == null ? waiting : f.recommendedCaptainCount == 0 ? 'لا رحلات سابقة كافية للتوقع'
          : 'تحتاج الذروة إلى ${f.recommendedCaptainCount} كابتن',
      _ when f == null => key == 'forecast-name-0' ? waiting : '',
      _ when zone == null => '',
      _ when key.startsWith('forecast-name-') => zone.zoneName,
      _ => f!.recommendedCaptainCount == 0 ? 'لا توقع بعد' : '${_forecastLevels[zone.demand]} • ${_clock(zone.peakAt)}',
    });
  }

  Future<void> _loadAnalytics(BuildContext c) async {
    await _reporting!.loadAnalytics();
    final error = _reporting!.overviewError('getAnalyticsSummary');
    if (error != null && _currentRoute(c)) _notice(c, error);
  }

  /// Original 36 narrows the open report or makes a file of it.
  Future<bool> _activateReports(BuildContext c, int screen, ScreenAction action) async {
    // The alerts counted here are urgent support tickets; those open in support.
    if (screen == 1 && action.target == 20 && dependencies.enableSupport) {
      _go(c, 19);
      return true;
    }
    if (screen == 27 && action.target == 29) {
      if (_mayReport('getDemandForecast')) { _go(c, 29); return true; }
      _notice(c, 'ليست لديك صلاحية عرض توقع الطلب');
      return true;
    }
    final target = action.target;
    if (screen == 22 && target == 36) {
      if (!_canExport) { _notice(c, 'لا تملك صلاحية تصدير التقارير'); return true; }
      final kind = await chooseFrom(c, 'أي تقرير تريد تصديره؟', [for (final e in reportNames.entries) (e.key, e.value)]);
      if (kind == null || !_currentRoute(c)) return true;
      _openReport = null;
      _exportKind = kind;
      _format = 'csv';
      _go(c, 36);
      return true;
    }
    if (screen == 52 && target == 36) { _go(c, 36, replace: true); return true; }
    if (screen == 53 && target == 22) {
      if (action.id == 'control-53-fig-32:2906') {
        await _openExport(c);
      } else {
        Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/22');
      }
      return true;
    }
    if (reportKinds.containsKey(screen) && target == 36) {
      _exportKind = reportKinds[screen];
      _format = null;
    }
    if (screen == 1 && (target == 22 || target == 27) || screen == 22 && reportKinds.containsKey(target) ||
        reportKinds.containsKey(screen) && target == 36) {
      _go(c, target!);
      return true;
    }
    if (screen != 36 || action.target == null && !action.id.startsWith('control-36-report-')) return false;
    if (_exporting) return true;
    switch (action.id) {
      case 'control-36-report-format':
        if (!_canExport) { _notice(c, 'لا تملك صلاحية تصدير التقارير'); return true; }
        final file = await chooseFrom(c, 'الصيغة', [if (_openReport != null) ('', 'عرض على الشاشة'), ('pdf', 'ملف PDF للطباعة والمشاركة'), ('csv', 'ملف CSV يُفتح في Excel')]);
        if (file != null) _format = file.isEmpty ? null : file;
      case 'control-36-report-period':
        final days = await chooseFrom(c, 'الفترة', [for (final e in reportPeriods.entries) (e.key, e.value)]);
        if (days != null) _reportDays = days;
      case 'control-36-report-city':
        final session = auth.session;
        try {
          final page = await dependencies.api.listCities(limit: 100);
          if (!_currentRoute(c) || !identical(session, auth.session)) return true;
          final city = await chooseFrom<City?>(c, 'المدينة', [(const City(id: '', name: '', enabled: true), 'كل المدن المتاحة لك'),
            for (final v in page.items) (v, v.name)]);
          if (city != null) _reportCity = city.id.isEmpty ? null : city;
        } catch (_) {
          if (_currentRoute(c)) _notice(c, 'تعذر تحميل المدن. أعد المحاولة.');
        }
      default:
        if (_toFile) {
          await _exportReport(c);
        } else if (_openReport case final open?) {
          await _loadReport(c, open);
          if (_currentRoute(c) && _reporting!.detailError == null) Navigator.of(c).pop();
        }
    }
    _changed();
    return true;
  }
  final _fields = <String, TextEditingController>{};
  TextEditingController field(String id) =>
      _fields.putIfAbsent(id, TextEditingController.new);
  String _text(String id) => field(id).text.trim();
  bool _disposed = false;
  String? _actor;
  bool _adminOtp = false;
  String? _adminPassword;
  String? _requestedPhone;
  bool _operation = false;
  bool _placesLoaded = false;
  int _savedOffset = 0;
  int _resultOffset = 0;
  String? _placeKind;
  SavedPlace? _editing;
  Address? _address;
  int? _editor;
  bool _profileLoaded = false;
  Preferences? _preferences;
  int _epoch = 0;

  void _changed() {
    if (_disposed) return;
    _syncGps();
    if(_tracking!=null&&(!_trackingAllowed||!identical(_trackingSession,auth.session)||
        _tracking?.tripId!=_trackingTrip?.id))_clearTracking();
    final actor = auth.session?.actorId;
    if (_actor != actor) {
      _epoch++;
      return;
    }
    notifyListeners();
  }

  /// Sample amounts were Latin; a real one ends with the Arabic currency, which
  /// left-to-right text would put before the number.
  Widget _replacement(Text original, String text) => Text(
    text,
    style: original.style,
    textDirection: text.contains('ر.ي') ? TextDirection.rtl : original.textDirection,
    textAlign: original.textAlign ?? (original.textDirection == TextDirection.ltr ? TextAlign.left : null),
    textHeightBehavior: original.textHeightBehavior,
    maxLines: 1,
    overflow: TextOverflow.ellipsis,
  );

  Widget _input(
    String key,
    Text original, {
    bool secret = false,
    TextInputType? keyboard,
    int? length,
    bool digits = false,
    String? hint,
    bool enabled = true,
  }) => TextField(
    key: ValueKey('design-field-$key'),
    controller: field(key),
    enabled:
        enabled && !auth.busy && !_operation && !profile.busy && !places.busy,
    obscureText: secret,
    maxLines: 1,
    keyboardType: keyboard,
    textInputAction: key == 'query'
        ? TextInputAction.search
        : TextInputAction.done,
    textDirection: original.textDirection,
    textAlign: original.textAlign ?? TextAlign.start,
    style: original.style,
    cursorHeight: 18,
    inputFormatters: [
      if (digits) FilteringTextInputFormatter.digitsOnly,
      if (length != null) LengthLimitingTextInputFormatter(length),
    ],
    decoration: InputDecoration.collapsed(
      hintText: hint ?? '',
      hintStyle: original.style,
    ),
    onChanged: key == 'query' && _fare != null ? (value) {
      _clearFare();
      locations.queryChanged(value);
    } : null,
    onSubmitted: key == 'query' ? (_) => _submitSearch?.call() : null,
  );

  VoidCallback? _submitSearch;
  SavedPlace? _saved(int row) => _savedOffset + row < places.items.length
      ? places.items[_savedOffset + row]
      : null;
  Address? _result(int row) => _resultOffset + row < locations.items.length
      ? locations.items[_resultOffset + row]
      : null;
  String _savedKind(String kind) =>
      places.items
          .where((p) => p.kind == kind)
          .map((p) => p.address.label)
          .firstOrNull ??
      'غير محفوظ';

  @override
  Widget value(String key, Text original) {
    if (key == 'trip-start-input') {
      return _input(key,original,secret:true,digits:true,length:6,keyboard:TextInputType.number,
          enabled:_dispatch?.trip?.status == 'arrived' && _dispatch?.busy == false && (_dispatch?.unresolved == false || _dispatch?.needsOriginalStartCode==true));
    }
    if(key.startsWith('captain-document-'))return _documentValue(key,original);
    if (key.startsWith('forecast-')) return _forecastValue(key, original);
    if(key.startsWith('report-')||key.startsWith('analytics-')||key.startsWith('chart-'))return _reportValue(key,original);
    if (key == 'safety-notes') return _input(key, original, length: 2000, hint: 'أدخل التفاصيل', enabled: _safety?.incident != null);
    if (key.startsWith('system-') || key.startsWith('security-')) return _systemValue(key, original);
    if (key.startsWith('risk-') || key == 'safety-count-fraud' && _risk != null) return _risk?.value(key, original) ?? _replacement(original, 'غير متاح');
    if (key.startsWith('epay-')) return _riderMoney?.value(key, original) ?? _captainMoney?.value(key, original) ?? _controlMoney?.value(key, original) ?? _replacement(original, 'غير متاح');
    if (key == 'settle-withdrawals-state' && _controlMoney != null) return _controlMoney!.value(key, original);
    if (key.startsWith('control-confirm-') && _controlMoney?.reviewing == true) return _controlMoney!.value(key, original);
    if ((key == 'cash-payment-wallet' || key == 'cash-payment-provider') && _riderMoney != null) return _riderMoney!.value(key, original);
    if (key.startsWith('settle-')) return _settlements?.value(key, original) ?? _replacement(original, 'غير متاح');
    if (key.startsWith('control-confirm-') && _settlements?.reviewing == true) return _settlements!.value(key, original);
    if (key.startsWith('expense-')) return _expenses?.value(key, original) ?? _replacement(original, 'غير متاح');
    if (key.startsWith('zone-') || key.startsWith('fleet-') || key.startsWith('demand-')) return _zones?.value(key, original) ?? _replacement(original, 'غير متاح');
    if (key.startsWith('outcome-')) return _notices?.value(key, original) ?? original;
    if (key.startsWith('notice-')) return _notices?.value(key, original) ?? _replacement(original, 'غير متاح');
    if (key.startsWith('promo-')) return _promotions?.value(key, original) ?? _replacement(original, 'غير متاح');
    if (key.startsWith('homeward-')) return _homewardValue(key, original);
    if (key.startsWith('rules-')) return _ruleValue(key, original);
    if (key.startsWith('privacy-')) return _privacyValue(key, original);
    if (key.startsWith('safety-')) return _replacement(original, _safetyScreens?.text(key) ?? 'غير متاح');
    if(key.startsWith('support-'))return _replacement(original,_supportText(key));
    if(key.startsWith('control-audit-'))return _replacement(original,_auditText(key));
    if(key.startsWith('control-staff-')||key.startsWith('control-role-'))return _staffValue(key,original);
    if(key.startsWith('captain-join-')||key.startsWith('captain-vehicle-'))return _joiningValue(key,original);
    if(key=='control-account-notes'&&_account?.target!=null)return _input(key,original,length:500,enabled:!_account!.busy);
    if(key.startsWith('control-rider-')||key.startsWith('control-filter-'))return _replacement(original,_lists?.text(key)??'غير متاح');
    if(key.startsWith('control-account-')||key.startsWith('control-confirm-'))return _replacement(original,_accountText(key));
    if(key.startsWith('control-document-'))return _reviewValue(key,original);
    if(key.startsWith('control-captain'))return _replacement(original,_captainsText(key));
    if(key=='control-reassign-reason')return _reassignReason(original);
    if(key.startsWith('control-reassign-'))return _replacement(original,_reassignText(key));
    if(key.startsWith('control-trip-'))return _replacement(original,_controlTripText(key));
    if(key.startsWith('no-show-')){
      final d=_dispatch;
      return _replacement(original,switch(key){
        'no-show-title'=>'بلاغ عدم حضور الراكب',
        'no-show-wait'=>'يتحقق الخادم',
        'no-show-reason'=>'بلاغ الكابتن',
        'no-show-fee'=>'دون رسوم',
        'no-show-confirm'=>d?.busy==true?'جارٍ التحقق':d?.unresolved==true?'إعادة المحاولة':'تأكيد البلاغ',
        _=>'غير متاح',
      });
    }
    if(key=='rating-stars')return _stars(original);
    if(key=='rating-comment')return _input(key,original,length:1000,hint:'اختياري',
        enabled:_ratings?.trip!=null&&_ratings?.busy!=true&&_ratings?.locked!=true);
    if(key=='rating-send')return _replacement(original,_ratings?.busy==true?'جارٍ الإرسال':
        _ratings?.locked==true?'إعادة المحاولة':'إرسال التقييم');
    if(key.startsWith('received-'))return _replacement(original,_receivedText(key));
    if(key=='performance-unavailable')return _replacement(original,_insight?.performance(original.data)??'غير متاح');
    if(key.startsWith('history-'))return _replacement(original,_historyText(key));
    if(key.startsWith('pickup-')) {
      final candidate=_devicePickup?.candidate;
      final text=_replacement(original,_pickupText(key));
      // Full canonical address remains accessible even if the original title
      // slot is shorter than the provider address.
      return key=='pickup-title'&&candidate!=null
          ? Tooltip(message:candidate.formattedAddress,child:text):text;
    }
    if (key.startsWith('offer-')) return _replacement(original,_dispatchText(key));
    if(key=='trip-map')return _trackingMapText(original,_riderTripText(key));
    if(key=='captain-trip-map')return _trackingMapText(original,_captainTripText(key));
    if (key.startsWith('captain-trip-')) return _replacement(original,_captainTripText(key));
    if (key == 'trip-cancel-reason') return _cancellationSelector(original);
    if (key.startsWith('receipt-')) return _replacement(original,_receiptText(key));
    if (key.startsWith('trip-')) return _replacement(original, _riderTripText(key));
    if (key == 'break-status') return Text(_duty == null ? 'غير متاح' : _breakText(key), style: original.style, textAlign: original.textAlign, textDirection: TextDirection.rtl, maxLines: 2);
    if (key.startsWith('break-')) return _replacement(original, _breakText(key));
    if (key.startsWith('duty-')) return _replacement(original, _dutyText(key));
    if (key.startsWith('cash-payment-')) {
      final available = _cashBooking?.cash != null;
      return _replacement(original, switch (key) {
        'cash-payment-name' => available ? _cashBooking!.cash!.label : 'النقد غير متاح',
        'cash-payment-description' => available ? 'الدفع للكابتن' : 'تعذر التحقق من طريقة الدفع',
        _ => 'غير متاح',
      });
    }
    if (key.startsWith('earnings-')) return _replacement(original, _cashEarningsText(key));
    if (key.startsWith('wallet-')) return _replacement(original, _walletText(key));
    if (key.startsWith('inbox-')) {
      if (!_readSessionCurrent) {
        return _replacement(original, key.endsWith('-1-title') ? 'الإشعارات غير متاحة' : '');
      }
      return _replacement(original, _inboxSlots?.textFor(key, offset: _noticeOffset) ?? '');
    }
    if (key.startsWith('category-')) return _categoryValue(key, original);
    if (key.startsWith('control-pricing-') || key.startsWith('control-commission-')) return _pricingValue(key, original);
    if (key.startsWith('fare-')) {
      final slots = _fareSlots;
      if (key == 'fare-empty-title' || key == 'fare-empty-description') {
        final noVehicles = !_fareLoading && slots?.showNoVehicles == true;
        if (noVehicles) return _replacement(original, original.data ?? '—');
        final title = _fareLoading ? 'جارٍ البحث' : 'تعذر جلب العروض';
        return _replacement(original, key == 'fare-empty-title'
          ? title : 'أعد المحاولة بعد التحقق من الموقع والخدمة');
      }
      final parts = key.split('-');
      final screen = int.tryParse(parts.last);
      final text = switch (key) {
        'fare-pickup' => _farePickup?.label ?? '—',
        'fare-destination' => _fareDestination?.label ?? '—',
        'fare-payment' => _cashBooking == null ? 'الدفع غير متاح' : _cashBooking!.cashConfirmed ? _cashBooking!.cash!.label : 'اختر طريقة الدفع',
        _ when screen != null && parts[1] == 'price' => slots?.priceText(screen, discount: _promotions?.desk.discountFor(slots.quoteForScreen(screen))) ?? '—',
        _ when screen != null && parts[1] == 'eta' => _fareEta(screen),
        _ => '—',
      };
      return _replacement(original, text);
    }
    switch (key) {
      case 'phone':
        return _input(
          key,
          original,
          keyboard: TextInputType.phone,
          hint: '+967 7XX XXX XXX',
          length: 16,
          enabled: auth.challenge == null,
        );
      case 'otp':
        return _input(
          key,
          original,
          keyboard: TextInputType.number,
          length: 6,
          digits: true,
          secret: true,
          hint: '••••••',
        );
      case 'admin-email':
        return _input(
          key,
          original,
          keyboard: TextInputType.emailAddress,
          hint: 'admin@nuqla.example',
          enabled: !_adminOtp,
        );
      case 'admin-secret-label':
        return _replacement(
          original,
          _adminOtp ? 'رمز تطبيق المصادقة' : 'كلمة المرور',
        );
      case 'admin-secret':
        return _input(
          key,
          original,
          secret: true,
          keyboard: _adminOtp
              ? TextInputType.number
              : TextInputType.visiblePassword,
          length: _adminOtp ? 6 : 256,
          digits: _adminOtp,
          hint: '••••••',
        );
      case 'name':
        return _input(
          key,
          original,
          length: 100,
          hint: 'الاسم',
          enabled: _profileLoaded && profile.profile != null,
        );
      case 'email':
        return _input(
          key,
          original,
          keyboard: TextInputType.emailAddress,
          length: 254,
          enabled: _profileLoaded && profile.profile != null,
        );
      case 'emergency':
        return _input(
          key,
          original,
          keyboard: TextInputType.phone,
          length: 16,
          hint: '+967',
          enabled: _profileLoaded && profile.profile != null,
        );
      case 'profile-name':
        return _replacement(original, profile.profile?.fullName ?? '—');
      case 'profile-phone':
        return _replacement(original, profile.profile?.phone ?? '—');
      case 'place-label':
        return _input(key, original, length: 100, hint: 'اسم المكان');
      case 'place-address':
        return _replacement(
          original,
          _address?.formattedAddress ?? 'اختر الموقع',
        );
      case 'query':
        return _input(key, original, hint: original.data, length: 200);
      case 'language':
        return _replacement(
          original,
          _preferences == null
              ? '—'
              : _preferences!.language == 'ar'
              ? 'العربية'
              : 'English',
        );
      case 'push':
        return _replacement(
          original,
          _preferences == null
              ? '—'
              : _preferences!.pushEnabled
              ? 'مفعلة'
              : 'متوقفة',
        );
      case 'home-address':
        return _replacement(original, _savedKind('home'));
      case 'work-address':
        return _replacement(original, _savedKind('work'));
      case 'dashboard-chart-label':
        return _replacement(original, _chartDays(1).isEmpty ? 'الأداء — غير متاح' : 'رحلات آخر 7 أيام');
      case 'unavailable':
        return _replacement(original, _dashboardText(original.data) ?? '—');
      case 'current-location':
      case 'recent-0':
      case 'recent-1':
      case 'recent-address-0':
      case 'recent-address-1':
        return _replacement(original, '—');
    }
    if (key.startsWith('saved-title-'))
      return _replacement(
        original,
        _saved(int.parse(key.split('-').last))?.label ?? '—',
      );
    if (key.startsWith('saved-address-'))
      return _replacement(
        original,
        _saved(int.parse(key.split('-').last))?.address.formattedAddress ?? '—',
      );
    if (key.startsWith('result-title-'))
      return _replacement(
        original,
        _result(int.parse(key.split('-').last))?.label ?? '—',
      );
    if (key.startsWith('result-address-'))
      return _replacement(
        original,
        _result(int.parse(key.split('-').last))?.formattedAddress ?? '—',
      );
    return original;
  }

  bool _live(BuildContext c, int epoch) =>
      !_disposed && c.mounted && epoch == _epoch;
  void _notice(BuildContext c, String text) {
    if (c.mounted)
      // The newest message matters most, so it never waits for an older one.
      ScaffoldMessenger.of(c)..hideCurrentSnackBar()..showSnackBar(SnackBar(content: Text(text)));
  }

  void _go(BuildContext c, int id, {bool replace = false}) {
    if (!c.mounted) return;
    FocusScope.of(c).unfocus();
    if (replace) {
      Navigator.of(c).pushReplacementNamed('/screen/$id');
    } else {
      Navigator.of(c).pushNamed('/screen/$id');
    }
  }

  String? _normalizePhone(String value) {
    var s = value.replaceAll(RegExp(r'[\s-]'), '');
    if (RegExp(r'^7[0-9]{8}$').hasMatch(s)) s = '+967$s';
    return RegExp(r'^\+9677[0-9]{8}$').hasMatch(s) ? s : null;
  }

  Future<void> _request(BuildContext c, {bool resend = false}) async {
    final phone = resend ? _requestedPhone : _normalizePhone(_text('phone'));
    if (phone == null) {
      _notice(c, 'أدخل رقم هاتف يمني صحيح');
      return;
    }
    final current = auth.challenge;
    if (resend &&
        current != null &&
        current.resendAfter.isAfter(DateTime.now().toUtc())) {
      _notice(c, 'لم ينته وقت انتظار إعادة الإرسال');
      return;
    }
    await auth.request(phone);
    if (!c.mounted) return;
    if (auth.error != null || auth.challenge == null) {
      _notice(c, auth.error ?? 'تعذر إرسال الرمز');
      return;
    }
    _requestedPhone = phone;
    field('otp').clear();
    if (role == 'rider')
      _go(c, 12, replace: resend);
    else
      _notice(c, 'أدخل رمز التحقق المرسل');
  }

  Future<void> _verify(BuildContext c) async {
    final code = _text('otp');
    if (auth.challenge == null || !RegExp(r'^[0-9]{6}$').hasMatch(code)) {
      _notice(c, 'أدخل رمز التحقق المكوّن من 6 أرقام');
      return;
    }
    await auth.verify(code);
    if (!c.mounted) return;
    if (auth.session == null) {
      if (role == 'rider')
        _go(c, 49);
      else
        _notice(c, auth.error ?? 'رمز غير صحيح');
    }
  }

  (String, GeoPoint)? _home;
  int _homeHours = 2;

  bool get _homewardReady => _duty != null && dependencies.enableHomeward;
  Widget _homewardValue(String key, Text original) {
    final active = _duty?.data?.homeward;
    return _replacement(original, !_homewardReady ? 'غير متاح' : switch (key) {
      'homeward-place' => _home?.$1 ?? (active != null ? 'الوجهة المحددة' : 'اختر وجهتك'),
      'homeward-until' => active != null ? 'حتى ${_clock(active.until)}' : 'حتى ${_clock(DateTime.now().add(Duration(hours: _homeHours)))}',
      'homeward-button' => active != null ? 'إيقاف وضع العودة' : 'تفعيل وضع العودة',
      _ => '—',
    });
  }
  static String _clock(DateTime at) {
    final t = at.toUtc().add(const Duration(hours: 3));
    return '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}';
  }
  static String _hoursText(int h) => h == 1 ? 'ساعة واحدة' : h == 2 ? 'ساعتان' : '$h ساعات';

  /// Null when the tap belongs to another feature.
  Future<bool?> _activateHomeward(BuildContext c, int screen, ScreenAction action) async {
    if (!_homewardReady || action.target == null) return null;
    if (screen == 53 && action.target == 29) return false;
    if (screen != 29) return null;
    final duty = _duty!;
    if (duty.busy || locations.busy || _dutyChanging) return true;
    final active = duty.data?.homeward;
    if (action.id == 'homeward-place' || action.id == 'homeward-until') {
      if (active != null) { _notice(c, 'أوقف وضع العودة أولًا لتغيير الوجهة أو الوقت'); return true; }
      if (action.id == 'homeward-until') {
        final hours = await chooseFrom(c, 'مدة وضع العودة', [for (final h in const [1, 2, 3, 4, 6, 8]) (h, _hoursText(h))]);
        if (hours != null) { _homeHours = hours; notifyListeners(); }
        return true;
      }
      final query = await askForText(c, 'إلى أين تعود؟', 'اسم الحي أو الشارع', action: 'بحث', length: 100);
      if (query == null || !_currentRoute(c)) return true;
      if (query.trim().length < 2) { _notice(c, 'اكتب حرفين على الأقل'); return true; }
      await locations.search(query);
      if (!_currentRoute(c)) return true;
      if (locations.items.isEmpty) { _notice(c, locations.error ?? 'لا توجد نتائج لهذا الاسم'); return true; }
      final place = await chooseFrom(c, 'اختر وجهتك', [for (final a in locations.items) (a, a.formattedAddress.isEmpty || a.formattedAddress == a.label ? a.label : '${a.label} • ${a.formattedAddress}')]);
      locations.clear();
      if (place != null) { _home = (place.label, place.point); notifyListeners(); }
      return true;
    }
    if (active == null && _home == null) { _notice(c, 'اختر وجهتك أولًا'); return true; }
    _dutyChanging = true;
    final gps = _gps;
    try {
      // Location updates change the version, so they wait until this is stored.
      await gps?.hold();
      final done = await duty.load() && (duty.data!.availability != 'online' ? false : await duty.setHomeward(
        active != null ? null : HomewardMode(destination: _home!.$2, until: DateTime.now().toUtc().add(Duration(hours: _homeHours)), enabled: true)));
      if (!_currentRoute(c)) return true;
      if (!done) { _notice(c, duty.error ?? 'ابدأ العمل أولًا ثم فعّل وضع العودة'); return true; }
      _notice(c, active != null ? 'توقف وضع العودة، وستصلك كل الطلبات' : 'ستصلك الطلبات التي تقرّبك من وجهتك فقط');
      if (active == null) _go(c, 1, replace: true);
    } finally {
      _dutyChanging = false;
      _syncGps(); gps?.release();
    }
    return true;
  }

  SystemController? _system;

  Widget _systemValue(String key, Text original) {
    final x = _system, waiting = x?.busy == true ? 'جارٍ التحميل' : 'غير متاح';
    if (key.startsWith('system-dot-')) {
      final s = x?.status;
      return Text(original.data ?? '', textDirection: original.textDirection, textAlign: original.textAlign, style: original.style?.copyWith(
        color: switch (s == null ? null : systemLevel(s, key.substring(11))) {
          'healthy' => null, 'degraded' => const Color(0xFFE09A1A), 'unavailable' => const Color(0xFFD64545), _ => const Color(0xFF9AAAB5),
        }));
    }
    if (key.startsWith('system-')) return _replacement(original, x?.status == null ? waiting : systemText(x!.status!, key.substring(7)));
    final p = x?.policy;
    return _replacement(original, p == null ? waiting : switch (key) {
      'security-mfa' => p.staffMfaRequired ? 'إلزامية لكل الموظفين' : 'غير مفعلة',
      'security-session' => _minutesText(x!.sessionMinutes!),
      'security-attempts' => '${x!.attempts}',
      'security-approval' => p.financialApprovalRequired ? 'مطلوب' : 'غير مطلوب',
      _ => '—',
    });
  }

  static String _minutesText(int m) => m % 60 == 0 ? (m == 60 ? 'ساعة واحدة' : m == 120 ? 'ساعتان' : m ~/ 60 <= 10 ? '${m ~/ 60} ساعات' : '${m ~/ 60} ساعة') : '$m دقيقة';

  List<ScreenAction> _systemActions(int screen) => _system == null || screen != 66 ? const [] : [
    for (final (i, (id, label)) in const [('mfa', 'المصادقة الثنائية'), ('session', 'انتهاء الجلسة'), ('attempts', 'حد محاولات الدخول'), ('approval', 'اعتماد العمليات المالية')].indexed)
      ScreenAction('security-$id', label, Rect.fromLTWH(20, _securityTop + i * 91, 350, 75), 66),
  ];
  static const _securityTop = 126.0;

  /// Null when the tap belongs to another feature.
  Future<bool?> _activateSystem(BuildContext c, int screen, ScreenAction action) async {
    final x = _system;
    if (x == null || action.target == null) return null;
    if (screen == 49 && x.saved) { x.seen(); Navigator.of(c).pop(); return true; }
    if (screen == 26 && action.target == 25 || screen == 25 && const [47, 66].contains(action.target)) return false;
    if (screen != 66) return null;
    if (x.busy) return true;
    if (x.policy == null) { await x.loadPolicy(); if (x.policy == null && _currentRoute(c)) _notice(c, x.error ?? 'ليست لديك صلاحية عرض سياسة الأمان'); return true; }
    if (action.id == 'security-mfa') { _notice(c, 'المصادقة الثنائية إلزامية ولا يمكن إيقافها'); return true; }
    if (action.id == 'security-approval') { _notice(c, 'اعتماد العمليات المالية من شخص ثانٍ إلزامي ولا يمكن إيقافه'); return true; }
    if (!x.canEdit) { _notice(c, 'ليست لديك صلاحية تعديل سياسة الأمان'); return true; }
    if (action.id == 'security-session') {
      final value = await chooseFrom(c, 'انتهاء الجلسة دون استخدام', [for (final m in {15, 30, 60, 120, 240, 480, x.sessionMinutes!}.toList()..sort()) (m, _minutesText(m))]);
      if (value != null) x.choose(minutes: value);
      return true;
    }
    if (action.id == 'security-attempts') {
      final value = await chooseFrom(c, 'حد محاولات الدخول', [for (var n = 3; n <= 10; n++) (n, '$n')]);
      if (value != null) x.choose(tries: value);
      return true;
    }
    final before = x.policy!;
    if (!x.changed) { _notice(c, 'لم تتغير أي قيمة'); return true; }
    final answer = await confirmChange(c, 'مراجعة سياسة الأمان', [
      if (x.sessionMinutes != before.sessionMinutes) 'انتهاء الجلسة: من ${_minutesText(before.sessionMinutes)} إلى ${_minutesText(x.sessionMinutes!)}',
      if (x.attempts != before.maxLoginAttempts) 'محاولات الدخول: من ${before.maxLoginAttempts} إلى ${x.attempts}',
      'تسري على كل الموظفين في كل المدن',
    ], const [('save', 'حفظ السياسة')]);
    if (answer == null || !_currentRoute(c) || !identical(x.policy, before)) return true;
    final done = await x.save();
    if (!_currentRoute(c)) return true;
    if (!done) { _notice(c, x.error ?? 'تعذر حفظ السياسة'); return true; }
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name != '/screen/66');
    _go(c, 49);
    return true;
  }

  DispatchRulesController? _rules;
  static const _ruleFields = {'rules-eta': 2, 'rules-distance': 2, 'rules-rating': 2, 'rules-fairness': 2, 'rules-radius': 3, 'rules-timeout': 0};

  void _fillRules() {
    final r = _rules!.rule;
    if (r == null) return;
    final values = [r.etaWeightBasisPoints, r.distanceWeightBasisPoints, r.ratingWeightBasisPoints, r.fairnessWeightBasisPoints, r.radiusMeters, r.offerTimeoutSeconds];
    for (final (i, e) in _ruleFields.entries.indexed) { field(e.key).text = e.value == 0 ? '${values[i]}' : plainNumber(values[i], e.value); }
  }

  Widget _ruleValue(String key, Text original) {
    final x = _rules, r = x?.rule;
    if (r == null) return _replacement(original, x?.busy == true ? 'جارٍ التحميل' : 'غير متاح');
    if (_ruleFields.containsKey(key)) {
      return _input(key, original, enabled: x!.canEdit && !x.busy, length: 6, keyboard: const TextInputType.numberWithOptions(decimal: true));
    }
    String weight(int v) => 'وزن ${plainNumber(v, 2)}%';
    return _replacement(original, switch (key) {
      'rules-view-eta' => weight(r.etaWeightBasisPoints),
      'rules-view-distance' => weight(r.distanceWeightBasisPoints),
      'rules-view-rating' => weight(r.ratingWeightBasisPoints),
      'rules-view-fairness' => weight(r.fairnessWeightBasisPoints),
      'rules-view-limit' => '${plainNumber(r.radiusMeters, 3)} كم • ${r.offerTimeoutSeconds} ثانية',
      _ => '—',
    });
  }

  /// Null when the tap belongs to another feature.
  Future<bool?> _activateRules(BuildContext c, int screen, ScreenAction action) async {
    final x = _rules;
    if (x == null || action.target == null) return null;
    if (screen == 49 && x.saved) { x.seen(); Navigator.of(c).pop(); return true; }
    if (action.target == 14 && (screen == 25 || screen == 26)) return false;
    if (screen == 14) {
      if (x.busy) return true;
      if (x.rule == null) { await x.load(); if (x.rule == null && _currentRoute(c)) _notice(c, x.error ?? 'ليست لديك صلاحية عرض قواعد التوزيع'); return true; }
      if (!x.canEdit) { _notice(c, 'ليست لديك صلاحية تعديل قواعد التوزيع'); return true; }
      return false;
    }
    if (screen != 31) return null;
    final rule = x.rule;
    if (x.busy) return true;
    if (rule == null || !x.canEdit) { _notice(c, 'ارجع إلى محرك التوزيع وحدّثه'); return true; }
    final v = [for (final e in _ruleFields.entries) e.value == 0 ? int.tryParse(_text(e.key)) : scaledNumber(field(e.key).text, e.value)];
    if (v.contains(null)) { _notice(c, 'أدخل أرقامًا صحيحة في كل الحقول'); return true; }
    final total = v[0]! + v[1]! + v[2]! + v[3]!;
    if (total != 10000) { _notice(c, 'مجموع الأوزان ${plainNumber(total, 2)}%، ويجب أن يكون 100%'); return true; }
    if (v[4]! < 500 || v[4]! > 50000) { _notice(c, 'نطاق البحث من 0.5 إلى 50 كم'); return true; }
    if (v[5]! < 10 || v[5]! > 120) { _notice(c, 'مهلة القبول من 10 إلى 120 ثانية'); return true; }
    final input = DispatchRuleInput(radiusMeters: v[4]!, offerTimeoutSeconds: v[5]!, maxAttempts: rule.maxAttempts, etaWeightBasisPoints: v[0]!,
        distanceWeightBasisPoints: v[1]!, ratingWeightBasisPoints: v[2]!, fairnessWeightBasisPoints: v[3]!);
    final lines = dispatchDifferences(dispatchInput(rule), input);
    if (lines.isEmpty) { _notice(c, 'لم تتغير أي قيمة'); return true; }
    final answer = await confirmChange(c, 'مراجعة قواعد التوزيع', [...lines, 'تسري فورًا على العروض الجديدة في كل المدن'], const [('save', 'حفظ القواعد')]);
    if (answer == null || !_currentRoute(c) || !identical(x.rule, rule)) return true;
    final done = await x.save(input);
    if (!_currentRoute(c)) return true;
    if (!done) {
      // Someone else changed the rules: show their values before another try.
      if (!identical(x.rule, rule)) _fillRules();
      _notice(c, x.error ?? 'تعذر حفظ القواعد');
      return true;
    }
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/14');
    _go(c, 49);
    return true;
  }

  AccountPrivacy? _privacy;
  Widget _privacyValue(String key, Text original) {
    final x = _privacy;
    if (key == 'privacy-code' && x?.codeSent == true) {
      return _input(key, original, digits: true, length: 6, keyboard: TextInputType.number, hint: 'أدخل الرمز المرسل', enabled: !x!.busy);
    }
    return _replacement(original, x == null ? 'غير متاح' : switch (key) {
      'privacy-reason' => deletionReasons[x.reason] ?? 'اختياري',
      'privacy-wallet' => switch (_wallet?.wallet) { null => _wallet == null ? 'لا يوجد رصيد للتسوية' : _wallet!.busy ? 'جارٍ التحميل' : 'غير متاح',
        final w when w.available.minorUnits + w.held.minorUnits == 0 => 'لا يوجد رصيد للتسوية', final w => 'رصيدك ${_money(w.available)} • أنفقه أو حوّله أولًا' },
      'privacy-code' => x.busy ? 'جارٍ الإرسال' : 'اضغط لإرسال الرمز إلى هاتفك',
      _ => '—',
    });
  }

  List<ScreenAction> _privacyActions(int screen) {
    if (_privacy == null) return const [];
    ScreenAction at(String id, String label, double y, [double h = 75]) => ScreenAction('privacy-$id', label, Rect.fromLTWH(20, y, 350, h), screen);
    return switch ((role, screen)) {
      ('rider', 52) => [at('reason', 'سبب الحذف', 126), if (!_privacy!.codeSent) at('send', 'إرسال رمز التحقق', 308)],
      ('rider', 13) when _profileLoaded => [at('phone', 'تغيير رقم الهاتف', 216)],
      ('captain', 45) when _profileLoaded => [at('phone', 'تغيير رقم الهاتف', 217)],
      ('captain', 20) => [at('data', 'الخصوصية وإدارة البيانات', 267, 65)],
      _ => const [],
    };
  }

  /// Null when the tap belongs to another feature.
  Future<bool?> _activatePrivacy(BuildContext c, int screen, ScreenAction action) async {
    final x = _privacy;
    if (x == null) return null;
    if (role == 'rider' && action.target == 52 && (screen == 10 || screen == 13)) return false;
    if (role == 'rider' && screen == 52 && action.target != null) {
      if (x.busy) return true;
      if (action.id == 'privacy-reason') {
        final value = await chooseFrom(c, 'سبب الحذف', [('', 'أفضّل عدم الذكر'), for (final e in deletionReasons.entries) (e.key, e.value)]);
        if (value != null) x.chooseReason(value.isEmpty ? null : value);
        return true;
      }
      if (!x.codeSent) {
        field('privacy-code').clear();
        final sent = await x.sendDeletionCode();
        if (_currentRoute(c)) _notice(c, sent ? 'أرسلنا رمز التحقق إلى هاتفك' : x.error ?? 'تعذر إرسال الرمز');
        return true;
      }
      final code = _text('privacy-code');
      if (code.length != 6) { _notice(c, 'أدخل الرمز المكون من 6 أرقام'); return true; }
      final answer = await confirmChange(c, 'حذف الحساب', const ['سيُسجَّل خروجك الآن من كل الأجهزة.',
        'تُحذف بياناتك نهائيًا بعد 30 يومًا. إذا سجّلت الدخول قبل ذلك يُلغى الطلب.',
        'تبقى سجلات الرحلات والإيصالات دون اسمك أو رقمك.'], const [('delete', 'حذف الحساب')]);
      if (answer == null || !_currentRoute(c)) return true;
      if (!await x.delete(code)) { if (_currentRoute(c)) _notice(c, x.error ?? 'تعذر حذف الحساب'); return true; }
      field('privacy-code').clear();
      if (c.mounted) await confirmChange(c, 'استلمنا طلب الحذف', const ['ستُحذف بياناتك بعد 30 يومًا. سجّل الدخول قبلها إن أردت الاحتفاظ بحسابك.'], const [], cancel: 'حسنًا');
      await auth.logout();
      return true;
    }
    if (action.id == 'privacy-phone') { await _changePhone(c, x); return true; }
    if (action.id == 'privacy-data') {
      await _leaveAsCaptain(c, x);
      return true;
    }
    return null;
  }

  /// The captain design has no deletion form, so the same steps are asked one after another.
  Future<void> _leaveAsCaptain(BuildContext c, AccountPrivacy x) async {
    if (x.busy) return;
    final wanted = await confirmChange(c, 'الخصوصية وإدارة البيانات', const ['يمكنك حذف حسابك بعد تسوية كل عمولاتك.',
      'يُسجَّل خروجك فورًا، وتُحذف بياناتك بعد 30 يومًا: الاسم والرقم والهوية وصور الوثائق ولوحة المركبة. إذا سجّلت الدخول قبل ذلك يُلغى الطلب.',
      'تبقى سجلات الرحلات والتسويات، ويبقى اسمك ومركبتك في رحلات الركاب الذين أوصلتهم.'], const [('request', 'حذف الحساب')]);
    if (wanted == null || !_currentRoute(c)) return;
    x.begin();
    final reason = await chooseFrom(c, 'سبب الحذف', [('', 'أفضّل عدم الذكر'), for (final e in deletionReasons.entries) (e.key, e.value)]);
    if (reason == null || !_currentRoute(c)) return;
    x.chooseReason(reason.isEmpty ? null : reason);
    if (!await x.sendDeletionCode()) { if (_currentRoute(c)) _notice(c, x.error ?? 'تعذر إرسال الرمز'); return; }
    while (_currentRoute(c)) {
      final code = (await askForValue(c, 'الرمز المرسل إلى هاتفك لحذف الحساب', '', code: true))?.trim();
      if (code == null || !_currentRoute(c)) return;
      if (!RegExp(r'^[0-9]{6}$').hasMatch(code)) { _notice(c, 'أدخل الرمز المكون من 6 أرقام'); continue; }
      if (!await x.delete(code)) {
        if (_currentRoute(c)) _notice(c, x.error ?? 'تعذر حذف الحساب');
        if (x.codeSent) continue;
        return;
      }
      if (c.mounted) await confirmChange(c, 'استلمنا طلب الحذف', const ['ستُحذف بياناتك بعد 30 يومًا. سجّل الدخول قبلها إن أردت الاحتفاظ بحسابك.'], const [], cancel: 'حسنًا');
      await auth.logout();
      return;
    }
  }

  Future<void> _changePhone(BuildContext c, AccountPrivacy x) async {
    final typed = await askForText(c, 'رقم الهاتف الجديد', '+967 7XX XXX XXX', action: 'إرسال الرمز', length: 16);
    if (typed == null || !_currentRoute(c)) return;
    final phone = _normalizePhone(typed);
    if (phone == null) { _notice(c, 'أدخل رقمًا يمنيًا صحيحًا'); return; }
    if (!await x.sendPhoneCode(phone)) { if (_currentRoute(c)) _notice(c, x.error ?? 'تعذر إرسال الرمز'); return; }
    while (_currentRoute(c) && x.phoneCodeUsable) {
      final code = await askForValue(c, 'الرمز المرسل إلى \u2066$phone\u2069', '', code: true);
      if (code == null || !_currentRoute(c)) return;
      final version = profile.profile?.version;
      if (version == null) return;
      final changed = await x.confirmPhone(code.trim(), version);
      if (changed != null) profile.replace(changed);
      if (!_currentRoute(c)) return;
      _notice(c, changed != null ? 'تم تغيير رقمك. استخدمه في الدخول القادم' : x.error ?? 'تعذر تغيير الرقم');
      if (changed != null) return;
    }
  }

  Future<void> _loadProfile(BuildContext c, {bool edit = false}) async {
    final epoch = _epoch;
    if (profile.busy) return;
    _profileLoaded = false;
    if (await profile.load() && (c.mounted && _live(c, epoch))) {
      _profileLoaded = true;
      if (edit) {
        final p = profile.profile!;
        field('name').text = p.fullName;
        field('email').text = p.email ?? '';
        field('emergency').text = p.emergencyPhone ?? '';
      }
      notifyListeners();
    } else if ((c.mounted && _live(c, epoch)) && profile.error != null) {
      _notice(c, profile.error!);
    }
  }

  Future<void> _loadPlaces(BuildContext c) async {
    final epoch = _epoch;
    await places.load();
    if (!(c.mounted && _live(c, epoch))) return;
    if (places.error != null) {
      _notice(c, places.error!);
      return;
    }
    _placesLoaded = true;
    _savedOffset = 0;
    notifyListeners();
    if (ModalRoute.of(c)?.settings.name == '/screen/21' &&
        places.items.isEmpty) {
      _go(c, 47, replace: true);
    }
  }

  Future<void> _loadPreferences(BuildContext c) async {
    final epoch = _epoch;
    try {
      final p = await dependencies.api.getPreferences();
      if ((c.mounted && _live(c, epoch))) {
        _preferences = p;
        notifyListeners();
      }
    } catch (e) {
      if ((c.mounted && _live(c, epoch))) _notice(c, errorMessage(e));
    }
  }

  Future<void> _preference(BuildContext c, {bool language = false}) async {
    final p = _preferences;
    if (p == null || _operation) return;
    final epoch = _epoch;
    _operation = true;
    notifyListeners();
    try {
      final result = await dependencies.api.updatePreferences(
        body: Preferences(
          language: language ? (p.language == 'ar' ? 'en' : 'ar') : p.language,
          pushEnabled: language ? p.pushEnabled : !p.pushEnabled,
          marketingEnabled: p.marketingEnabled,
          autoTipBasisPoints: p.autoTipBasisPoints,
        ),
      );
      if ((c.mounted && _live(c, epoch))) {
        _preferences = result;
        _notice(c, 'تم حفظ التفضيلات');
      }
    } catch (e) {
      if ((c.mounted && _live(c, epoch))) _notice(c, errorMessage(e));
    } finally {
      _operation = false;
      if (!_disposed) notifyListeners();
    }
  }

  @override
  void enter(BuildContext context, int screen) {
    _navigator = Navigator.of(context);
    _settlements?.enter(context, screen);
    _riderMoney?.enter(context, screen);
    _captainMoney?.enter(context, screen);
    _controlMoney?.enter(context, screen);
    _risk?.enter(screen);
    _promotions?.enter(context, screen);
    _zones?.enter(context, screen);
    _notices?.enter(context, screen);
    _expenses?.enter(context, screen);
    if (screen == 1 || screen == 11) _insight?.loadWeek();
    if (screen == 21) _insight?.loadShift();
    if (_duty != null && screen == 43) _watchBreak(context);
    if (screen == 7) _insight?.loadTrip(_endedTrip, again: true);
    if (role == 'captain' && screen == 29 && _homewardReady && _duty!.data == null) unawaited(_duty!.load());
    if (_system != null && (screen == 47 || screen == 66)) {
      final x = _system!;
      unawaited((screen == 47 ? x.loadStatus() : x.loadPolicy()).then((done) {
        if (!done && context.mounted && _currentRoute(context)) _notice(context, x.error ?? 'ليست لديك صلاحية عرض هذه الشاشة');
      }));
    }
    if (_rules != null && screen == 14) unawaited(_rules!.load());
    if (_rules != null && screen == 31) _fillRules();
    if (_privacy != null && role == 'rider' && screen == 52) { field('privacy-code').clear(); _privacy!.begin(); }
    if (_safety != null) {
      if (role == 'control' && screen == 20) unawaited(_safety!.loadSummary());
      if ((role == 'rider' && const [41, 57].contains(screen) || role == 'captain' && screen == 18) && profile.profile == null) unawaited(_loadProfile(context));
    }
    if(_support!=null&&(role=='rider'&&screen==59||role=='control'&&screen==19)){
      unawaited((_lists?.enter(screen)??_support!.load()).then((_){if(_support!.error!=null&&_currentRoute(context))_notice(context,_support!.error!);}));
    }
    if(_audit!=null&&(screen==24||screen==75)){
      final x=_audit!;
      unawaited((screen==24?x.load():x.open()).then((_){if(x.error!=null&&_currentRoute(context))_notice(context,x.error!);}));
    }
    if(_staff!=null&&(screen==23||screen==35&&!_staff!.loaded)){
      final x=_staff!;
      unawaited(x.load().then((_){if(x.error!=null&&_currentRoute(context))_notice(context,x.error!);}));
    }
    if(role=='control'&&_captains!=null){
      if(screen==6){_suspendedList=false;unawaited(_fleetSummary?.loadCaptains());}
      if(screen==67)unawaited(_readCaptains(context,()=>_lists?.enter(67)??_captains!.load(_suspendedList?'suspended':'approved')));
      if(screen==68)unawaited(_readCaptains(context,()=>_captains!.load('pending')));
      if(screen==8){
        final captain=_captains!.selected;
        if(captain!=null)_review?.begin(captain.id);
        unawaited(_readCaptains(context,_captains!.loadDocuments));
      }
      if(screen==57)field('control-document-instructions').clear();
    }
    if(_ownDocuments!=null&&screen==16){_documentOffset=0;unawaited(_loadOwnDocuments(context));}
    if(_joining!=null&&auth.session!=null&&[23,24,25,53].contains(screen))unawaited(_enterJoining(context,screen));
    if(role=='control'&&screen==3&&_controlTrips!=null)unawaited(_lists?.enter(3)??_controlTrips!.load());
    if(screen==9&&_riders!=null)unawaited(_lists!.enter(9)!.then((_){if(_riders!.error!=null&&_currentRoute(context))_notice(context,_riders!.error!);}));
    if(role=='control'&&screen==5&&_reassign!=null){
      final selected=_controlTrips?.selected;
      if(selected!=null&&_reassign!.open(selected)){unawaited(_loadReassignment(context,_reassign!.load));}
      else{_reassign!.close();}
    }
    if(_history!=null&&screen==_historyScreen)unawaited(_history!.load());
    if(role=='captain'&&screen==50&&_ratings!=null)unawaited(_ratings!.loadReceived());
    if(screen!=20&&role=='rider'&&_pickupSession!=null) {
      _devicePickup?.clear();_pickupDestination=null;_pickupSession=null;_clearPickupMap();
    }
    if(dependencies.enableTripTracking) {
      _clearTracking();
      if(_trackingScreen(screen))unawaited(_loadTracking(context,screen));
    }
    if(dependencies.tripPollInterval!=null &&
        ((role=='rider'&&[32,33,34,35,36,9].contains(screen))||
         (role=='captain'&&[3,4,5,6,7].contains(screen)))) {
      _pollRoutes[context]=screen;
      _pollRoutes.removeWhere((c,_)=>!c.mounted);
      if(_tripPollTimer==null)_scheduleTripPoll();
    }
    if(dependencies.enableTripRecovery &&
        ((role=='rider'&&screen==2&&_cashBooking?.recoveryRequired==true)||
         (role=='captain'&&[1,21,53].contains(screen)&&_dispatch?.recoveryRequired==true))) {
      _recoverTrip(context).then((ok){
        if(ok&&_currentRoute(context)&&_duty!=null&&[1,21].contains(screen))_loadDuty(context,screen);
      });
    } else if (_duty != null && [1,21,43].contains(screen)) {
      final alreadyConfirmed = _confirmedDutyEntry == screen && _duty!.data != null;
      _confirmedDutyEntry = null;
      if (!alreadyConfirmed) _loadDuty(context, screen);
    }
    if(_gps!=null&&[3,4,5,6].contains(screen)&&
        _dispatch?.trip!=null&&!_gps!.authorized) {
      unawaited(_gps!.authorize());
    }
    if(role=='rider'&&screen==20&&_devicePickup!=null&&
        identical(_pickupSession,auth.session)) {
      unawaited(_capturePickup(context));
    }
    if (_cashBooking != null && screen == 22) _cashBooking!.loadCash();
    if (_cashBooking != null && screen == 35) _cashBooking!.loadCode();
    if (role == 'captain' && screen == 5 && _dispatch?.pendingKind != 'start') {
      field('trip-start-input').clear();
    }


    if (_cashEarnings != null) {
      if (screen == 8) {
        _cashEarnings!.load();
      } else {
        _cashEarnings!.reset();
      }
    }
    if (_wallet != null) {
      if (screen == _walletScreen || role == 'rider' && screen == 52) {
        _wallet!.loadWallet();
      } else if (screen == _walletHistoryScreen) {
        _wallet!.loadHistory();
      } else {
        _wallet!.reset();
      }
    }
    if (_inbox != null) {
      _noticeOffset = 0;
      _inbox!.reset();
      if (screen == _inboxScreen && _readSessionCurrent) _inbox!.load();
    }
    if (_categories != null) {
      if (screen == 11) {
        unawaited(_fleetSummary?.loadVehicles());
        _loadCategories();
      } else if (screen != 59 && screen != 49) {
        _resetCategories();
      }
    }
    if (role == 'control' && _controlPricing != null) {
      if (screen == 13) {
        _controlPricing!.load();
      } else if (![30, 58, 49].contains(screen)) {
        _controlPricing!..showZone(null)..reset();
      }
    }
    if (_reporting != null) {
      _reportScreen = screen;
      if (screen == 1 && _dashboardAllowed) _loadDashboard(context);
      if (screen == 27) unawaited(_loadAnalytics(context));
      if (screen == 29) unawaited(_loadForecast(context));
      if (reportKinds.containsKey(screen)) unawaited(_loadReport(context, screen));
    }
    if (auth.session == null) return;
    if (role == 'rider') {
      if (screen == 8 || screen == 13)
        _loadProfile(context, edit: screen == 13);
      if (screen == 21 || ([2, 3].contains(screen) && !_placesLoaded))
        _loadPlaces(context);
      if (screen == 10) _loadPreferences(context);
      if (screen == 3) _submitSearch = () => _search(context);
    } else if (role == 'captain') {
      if (screen == 45) _loadProfile(context, edit: true);
      if (screen == 20) _loadPreferences(context);
    }
  }

  void _editPlace(BuildContext c, int screen, SavedPlace? previous) {
    _editing = previous;
    _editor = screen;
    _placeKind =
        previous?.kind ??
        (screen == 14
            ? 'home'
            : screen == 15
            ? 'work'
            : 'other');
    _address = previous?.address;
    field('place-label').text =
        previous?.label ??
        (screen == 14
            ? 'المنزل'
            : screen == 15
            ? 'العمل'
            : '');
    field('query').clear();
    notifyListeners();
    _go(c, screen);
  }

  Future<void> _search(BuildContext c) async {
    if (!c.mounted || locations.busy) return;
    final query = _text('query');
    if (query.length < 2) {
      _notice(c, 'أدخل حرفين على الأقل للبحث');
      return;
    }
    final epoch = _epoch;
    FocusScope.of(c).unfocus();
    await locations.search(query);
    if (!(c.mounted && _live(c, epoch))) return;
    if (locations.error != null) {
      _notice(c, locations.error!);
      return;
    }
    _resultOffset = 0;
    notifyListeners();
    _go(c, locations.items.isEmpty ? 51 : 29);
  }

  Future<void> _savePlace(BuildContext c) async {
    if (places.busy) return;
    if (_address == null) {
      _go(c, 3);
      return;
    }
    if (_text('place-label').isEmpty || _placeKind == null) {
      _notice(c, 'أدخل اسم المكان');
      return;
    }
    final epoch = _epoch;
    final ok = await places.save(
      SavePlace(
        label: _text('place-label'),
        kind: _placeKind!,
        address: _address!,
      ),
      previous: _editing,
    );
    if (!(c.mounted && _live(c, epoch))) return;
    if (!ok) {
      _notice(c, places.error ?? 'تعذر حفظ المكان');
      return;
    }
    _editing = null;
    _editor = null;
    _address = null;
    _placeKind = null;
    _notice(c, 'تم حفظ المكان');
    _go(c, 21, replace: true);
  }

  Future<void> _deletePlace(BuildContext c, SavedPlace p) async {
    final yes = await showDialog<bool>(
      context: c,
      builder: (ctx) => AlertDialog(
        title: const Text('حذف المكان؟'),
        content: Text(p.label),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: const Text('إلغاء'),
          ),
          TextButton(
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('حذف'),
          ),
        ],
      ),
    );
    if (!c.mounted || yes != true) return;
    final epoch = _epoch;
    if (await places.delete(p) && (c.mounted && _live(c, epoch))) {
      _savedOffset = 0;
      notifyListeners();
      if (places.items.isEmpty) _go(c, 47, replace: true);
    } else if ((c.mounted && _live(c, epoch))) {
      _notice(c, places.error ?? 'تعذر الحذف');
    }
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen) => [...(_lists?.actions(screen.number,screen.actions)??_settlements?.actions(screen.number,_promoted(screen))??_promoted(screen)), ...?_safetyScreens?.actions(screen.number), ...?_expenses?.actions(screen.number), ..._privacyActions(screen.number), ..._systemActions(screen.number),
    if (role == 'captain' && screen.number == 29 && _homewardReady) ...const [
      ScreenAction('homeward-place', 'الوجهة', Rect.fromLTWH(20, 125, 350, 75), 29),
      ScreenAction('homeward-until', 'الوقت', Rect.fromLTWH(20, 216, 350, 75), 29),
    ]];

  List<ScreenAction> _promoted(ScreenSpec screen) {
    final own = _zones?.actions(screen.number, _screenActions(screen)) ?? _screenActions(screen);
    final paid = _riderMoney?.actions(screen.number, own) ?? _captainMoney?.actions(screen.number, own) ?? _controlMoney?.actions(screen.number, own) ?? own;
    final mine = _notices?.actions(screen.number, paid) ?? paid;
    return _promotions?.actions(screen.number, mine) ?? mine;
  }

  List<ScreenAction> _screenActions(ScreenSpec screen) {
    if (_wallet != null && screen.number == _walletHistoryScreen) {
      // Preview transaction cards must never open a sample receipt or trip.
      return screen.actions.where((a) => a.target == null).toList();
    }
    if (_inboxSlots != null && screen.number == _inboxScreen) {
      if (!_readSessionCurrent) {
        return screen.actions.where((a) => !_inboxSlots!.handlesAction(a.id)).toList();
      }
      return _inboxSlots!.actionsFor(screen, offset: _noticeOffset);
    }
    if (role == 'control' && screen.number == 11) {
      const rows = {
        'control-11-fig-32:2832': 0,
        'control-11-fig-32:2834': 1,
        'control-11-fig-32:2836': 2,
      };
      final result = <ScreenAction>[];
      for (final a in screen.actions) {
        final index = rows[a.id];
        if (index != null) {
          final category = _categoryAt(index);
          if (category != null) {
            result.add(ScreenAction(a.id, category.name, a.rect, null, visible: a.visible));
          }
        } else if (a.target == null || a.target == 8 && _captains?.canList == true) {
          result.add(a);
        }
      }
      return result;
    }
    final list = [...screen.actions];
    if(_ownDocuments!=null&&screen.number==16)return [for(final a in list)
      if(a.target==null)a
      else if(_documentKindAt(_ownDocumentRows[a.id]??-1) case final kind?)
        ScreenAction(a.id,_ownDocuments!.kinds[kind]!,a.rect,a.target,visible:a.visible)];
    if(_support!=null){
      ScreenAction at(String id,String label,double y,[double h=65])=>ScreenAction('support-$id',label,Rect.fromLTWH(20,y,350,h),screen.number);
      final extra=switch((role,screen.number)){
        ('rider',54)=>[at('category','الموضوع',126,75),at('trip','رقم الرحلة',217,75),at('message','الوصف',308,75),at('image','مرفقات',399,75)],
        ('rider',59)=>[at('row-0','التذكرة الأولى',120),at('row-1','التذكرة الثانية',196)],
        ('captain',27)=>[at('category','نوع المشكلة',125,75),at('message','الوصف',216,75),at('image','مرفقات',307,75)],
        ('captain',35)=>[at('conversation','المحادثة',272),at('conversation-files','المرفقات',348)],
        ('captain',46)=>[at('message','الرسالة',217,75),at('image','المرفق',308,75)],
        ('control',41)=>[at('conversation','المحادثة',500)],
        ('control',64)=>[at('status','الحالة',217,75),at('staff','المسؤول',308,75),at('message','الرد',399,75)],
        _=>const <ScreenAction>[],
      };
      if(extra.isNotEmpty)return [...list,...extra];
    }
    if(_account?.target!=null&&!_account!.restoring&&screen.number==39)return [...list,
      const ScreenAction('control-39-reason','السبب',Rect.fromLTWH(20,218,350,75),39),
      const ScreenAction('control-39-period','المدة',Rect.fromLTWH(20,310,350,75),39)];
    if(role=='control'&&screen.number==59)return [...list,
      const ScreenAction('control-59-status','حالة الخدمة',Rect.fromLTWH(20,308,350,75),59)];
    if(role=='control'&&screen.number==58)return [...list,
      const ScreenAction('control-58-category','الفئة',Rect.fromLTWH(20,217,350,75),58),
      const ScreenAction('control-58-start','تاريخ التفعيل',Rect.fromLTWH(20,399,350,75),58)];
    if(_audit!=null&&screen.number==75)return [...list,
      const ScreenAction('control-75-value-before','القيمة السابقة كاملة',Rect.fromLTWH(20,272,350,65),75),
      const ScreenAction('control-75-value-after','القيمة الجديدة كاملة',Rect.fromLTWH(20,348,350,65),75)];
    if(_staff!=null&&screen.number==35)return [...list,
      const ScreenAction('control-35-role','الدور',Rect.fromLTWH(20,307,350,75),35),
      const ScreenAction('control-35-city','المدينة',Rect.fromLTWH(20,398,350,75),35)];
    if(_staff!=null&&screen.number==44)return [...list,for(var i=0;i<6;i++)
      ScreenAction('control-44-group-$i',_staffGroups[i],Rect.fromLTWH(20,120+76.0*i,350,65),44)];
    if(_joining!=null&&auth.session!=null&&screen.number==23)return [...list,
      const ScreenAction('captain-23-city','المدينة',Rect.fromLTWH(20,307,350,75),23)];
    if(_joining!=null&&screen.number==24)return [...list,
      const ScreenAction('captain-24-identity','صورة الهوية',Rect.fromLTWH(20,216,350,75),24),
      const ScreenAction('captain-24-license','رخصة القيادة',Rect.fromLTWH(20,307,350,75),24)];
    if(_ownDocuments!=null&&screen.number==34)return [...list,
      const ScreenAction('captain-34-expiry','تاريخ الانتهاء',Rect.fromLTWH(20,218,350,75),34),
      const ScreenAction('captain-34-image','الصورة',Rect.fromLTWH(20,310,350,75),34)];
    if(_review!=null&&screen.number==8){
      final rows=_captains!.documents;
      return [...list,for(var i=0;i<rows.length&&i<3;i++)
        if(rows[i].file!=null&&_review!.canOpen)ScreenAction('control-08-document-$i',
            dependencies.documentKindLabels[rows[i].kind]??rows[i].kind,Rect.fromLTWH(20,_reviewRowTops[i],350,65),8)];
    }
    if(role=='control'&&[67,68].contains(screen.number)){
      return list.expand<ScreenAction>((a){
        final index=_captainRows[a.id];
        if(index==null)return [a];
        final row=_captainAt(index);
        if(row==null||_captains!.busy||screen.number==68&&!_captains!.canReadDocuments)return <ScreenAction>[];
        return [ScreenAction(a.id,_captainName(row),a.rect,a.target,visible:a.visible)];
      }).toList();
    }
    if(role=='control'&&[3,4,5,40,62,69].contains(screen.number)){
      final h=_controlTrips;
      if(screen.number==3){
        return list.expand<ScreenAction>((a){
          if(a.target==null||a.target==62&&h?.canList==true)return [a];
          final index=_controlTripRows[a.id],trip=index==null?null:_controlTripAt(index);
          if(trip==null||h?.canDetail!=true||h?.busy==true)return <ScreenAction>[];
          return [ScreenAction(a.id,_controlTripTitle(trip),a.rect,4,visible:a.visible)];
        }).toList();
      }
      if(screen.number==40&&h?.selected!=null&&h?.busy!=true){
        final x=_operatorCancel,t=h!.selected,quoted=x?.quoteFor(t)!=null;
        return [for(final a in list)
          if(a.target==null||a.target==5&&!quoted&&_reassign?.eligible(t)==true)a
          else if(a.id==_cancelRow&&x?.canQuote(t)==true)ScreenAction(a.id,'إلغاء الرحلة',a.rect,a.target)
          else if(a.id==_proceed&&quoted&&x?.canConfirm(t)==true)
            ScreenAction(a.id,_controlTripText('control-trip-proceed'),a.rect,a.target)
          else if(a.id=='control-40-fig-19:2222'&&_safetyScreens!=null)a
          else if(a.target==69&&a.id!=_cancelRow&&(a.id!=_proceed||!quoted))a];
      }
      if(screen.number==4||screen.number==40){
        return list.where((a)=>a.target==null||(h?.selected!=null&&h?.busy!=true&&
            (a.target==69||screen.number==4&&a.target==40))).toList();
      }
      if(screen.number==5){
        final r=_reassign;
        return [
          for(final a in list)
            if(a.target==null||r?.canSubmit==true)
              a.target==null?a:ScreenAction(a.id,_reassignText('control-reassign-confirm'),a.rect,a.target),
          // The original candidate rows become selectable; nothing is drawn
          // except the registry's existing selection outline.
          if(r?.canChoose==true)
            for(final (index,row) in r!.rows.indexed)
              ScreenAction('control-05-candidate-$index',
                r.captainId==row.captainId?'${row.displayName}، محدد':row.displayName,
                _reassignRows[index],5,selection:'candidate-${r.epoch}'),
        ];
      }
      return list.where((a)=>a.target==null).toList();
    }

    if(_ratings!=null&&screen.number==_ratingScreen){
      return list.where((a)=>a.target==null?_ratings?.busy!=true:_ratings?.canSubmit==true).toList();
    }

    if(_history!=null&&screen.number==_historyScreen){
      return list.where((a)=>a.target==null||(_history?.busy!=true&&
          _historyIndex(a)!=null&&_historyRow(_historyIndex(a)!)!=null)).map((a){
        final index=_historyIndex(a),row=index==null?null:_historyRow(index);
        return row==null?a:ScreenAction(a.id,_historyTitle(row),a.rect,a.target,visible:a.visible);
      }).toList();
    }
    if(_historyViewing&&screen.number==_historyDetailScreen){
      return list.where((a)=>a.target==null||
          (role=='captain'&&a.target==27&&_support!=null)||
          (role=='rider'&&a.target==56&&(_history?.canReceipt==true||_riderMoney!=null&&_unpaidTrip()!=null))||
          (role=='rider'&&a.target==37&&_ratings?.eligible(_history?.selected)==true)).toList();
    }
    if (_duty != null && screen.number == 47) {
      return [...list,
        const ScreenAction('break-minutes', 'المدة', Rect.fromLTWH(20, 126, 350, 75), 47),
        const ScreenAction('break-resume', 'استئناف العمل', Rect.fromLTWH(20, 217, 350, 75), 47)];
    }
    if (role == 'captain' && _dispatch != null) {
      if (screen.number == 1) {
        return list.map((a)=>a.target == 2
            ? ScreenAction(a.id,'التحقق من الطلبات',a.rect,a.target,visible:a.visible) : a).toList();
      }
      if (screen.number == 2) {
        if (_dispatch!.offer == null && !_dispatch!.unresolved) return [];
        return list.where((a)=>!_dispatch!.unresolved ||
            (_dispatch!.pendingKind == 'accept' && a.target == 3)).toList();
      }
      if(screen.number==31){
        final d=_dispatch!;
        return list.where((a)=>a.target==null
          ? !d.busy&&!d.unresolved
          : dependencies.enableReportedNoShow&&d.trip?.status=='arrived'&&!d.busy&&
            (!d.unresolved||d.pendingKind=='noShow')).toList();
      }
      if (screen.number == 52 && _dispatch!.unresolved) {
        return list.where((a)=>a.target == 1).toList();
      }
      if ([3,4,5,6,7].contains(screen.number)) {
        if (_dispatch!.trip == null) return [];
        return list.where((a)=>a.id!='captain-04-fig-32:2698'||
            (dependencies.enableReportedNoShow&&_dispatch!.trip?.status=='arrived'&&
              !_dispatch!.busy&&(!_dispatch!.unresolved||_dispatch!.pendingKind=='noShow'))).toList();
      }
    }

    if (role == 'rider' && [32,33,34,35,36,9,50].contains(screen.number)) {
      if (_cashBooking?.trip == null) {
        return list.where((a) => a.target == null).toList();
      }
      if ([32,33,35,36].contains(screen.number)) {
        final target = switch (screen.number) {32 => 33, 33 => 34, 35 => 36, _ => 37};
        return list.where((a) => a.target == target || a.target == null || _safety != null && (a.target == 41 || a.target == 57) ||
            (a.target == 38 && _cashBooking!.canRequestCancellation && _cancelReasons.isNotEmpty))
            .map((a) => a.target == target
                ? ScreenAction(a.id, 'تحديث حالة الرحلة', a.rect, a.target, visible: a.visible)
                : a).toList();
      }
      if (screen.number == 34) return list.where((a) => a.target == 35 || _safety != null && a.target == 57).toList();
      if (screen.number == 9) return list.where((a) => a.target == null ||
          (a.target == 56 && _cashBooking!.trip?.status == 'completed')||
          (a.target==37&&_ratings?.eligible(_cashBooking?.trip)==true)).toList();
    }

    if (role == 'rider') {
      if(_devicePickup!=null&&screen.number==20) {
        if(_devicePickup!.busy||_pickupMoving)return [];
        return list.map((a)=>ScreenAction(a.id,_pickupText('pickup-confirm'),a.rect,a.target,visible:a.visible)).toList();
      }
      if(_devicePickup!=null&&screen.number==30) {
        return list.map((a)=>ScreenAction(a.id,'تحديد الموقع',a.rect,a.target,visible:a.visible)).toList();
      }
      if (screen.number == 38) return list.where((a)=>_cashBooking?.cancellationUnresolved != true || a.target == 50).toList();
      if (screen.number == 56) return list.where((a)=>a.id == 'rider-56-fig-32:2662').toList();
      if (screen.number == 3) {
        // The real editable Figma text slot receives keyboard input.
        list.removeWhere((a) => a.target == 29);
        list.add(
          const ScreenAction(
            'design-search-submit',
            'بحث',
            Rect.fromLTWH(324, 110, 46, 57),
            29,
          ),
        );
      }
      if ([14, 15, 16].contains(screen.number)) {
        list.add(
          const ScreenAction(
            'design-select-address',
            'اختر الموقع',
            Rect.fromLTWH(20, 216, 350, 70),
            3,
          ),
        );
      }
      if (screen.number == 21) {
        // The original design has two saved-place rows and an add-place row.
        list.removeWhere((a) => a.target == 14 || a.target == 15);
        for (var i = 0; i < 2; i++) {
          list.add(
            ScreenAction(
              'design-saved-$i',
              _saved(i)?.label ?? 'مكان غير محفوظ',
              Rect.fromLTWH(20, 115.0 + 76 * i, 350, 65),
              null,
            ),
          );
        }
      }
      if (screen.number == 10) {
        list.add(
          const ScreenAction(
            'design-language',
            'اللغة',
            Rect.fromLTWH(20, 373, 350, 65),
            null,
          ),
        );
        list.add(
          const ScreenAction(
            'design-push',
            'إشعارات الرحلات',
            Rect.fromLTWH(20, 449, 350, 65),
            null,
          ),
        );
        list.add(
          const ScreenAction(
            'design-logout',
            'الخصوصية والأمان — تسجيل الخروج',
            Rect.fromLTWH(20, 525, 350, 65),
            null,
          ),
        );
      }
    } else if (role == 'captain' && screen.number == 20) {
      list.addAll(const [
        ScreenAction(
          'design-language',
          'اللغة',
          Rect.fromLTWH(20, 115, 350, 65),
          null,
        ),
        ScreenAction(
          'design-push',
          'الإشعارات',
          Rect.fromLTWH(20, 191, 350, 65),
          null,
        ),
        ScreenAction(
          'design-logout',
          'تسجيل الخروج',
          Rect.fromLTWH(20, 343, 350, 65),
          null,
        ),
      ]);
    }
    if (role == 'control' && screen.number == 36 && _reporting != null) {
      list.addAll(const [
        ScreenAction('control-36-report-period', 'اختيار الفترة', Rect.fromLTWH(20, 125, 350, 75), null),
        ScreenAction('control-36-report-city', 'اختيار المدينة', Rect.fromLTWH(20, 216, 350, 75), null),
        ScreenAction('control-36-report-format', 'اختيار الصيغة', Rect.fromLTWH(20, 398, 350, 75), null),
      ]);
    }
    if (role == 'control' && screen.number == 1) {
      if (_dashboardAllowed) {
        list.add(const ScreenAction('design-dashboard-refresh', 'تحديث لوحة العمليات',
          Rect.fromLTWH(20, 98, 350, 14), null));
      }
      list.add(
        const ScreenAction(
          'design-logout',
          'إدارة الجلسة وتسجيل الخروج',
          Rect.fromLTWH(20, 52, 350, 44),
          null,
        ),
      );
    }
    return list;
  }

  @override
  void longPress(BuildContext c, int screen, ScreenAction action) {
    if (role == 'rider' &&
        screen == 21 &&
        action.id.startsWith('design-saved-')) {
      final p = _saved(int.parse(action.id.split('-').last));
      if (p != null) _deletePlace(c, p);
    } else if ((role == 'rider' && screen == 12 && action.target == 2) ||
        (role == 'captain' &&
            screen == 44 &&
            auth.challenge != null &&
            action.target == 1)) {
      _request(c, resend: true);
    } else if (auth.session != null &&
        ((role == 'rider' && screen == 31 && action.target == 8) ||
            (role == 'control' && screen == 1))) {
      _confirmLogout(c);
    }
  }

  Future<void> _confirmLogout(BuildContext c) async {
    final yes = await showDialog<bool>(
      context: c,
      builder: (ctx) => AlertDialog(
        title: const Text('تسجيل الخروج؟'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: const Text('إلغاء'),
          ),
          TextButton(
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('تسجيل الخروج'),
          ),
        ],
      ),
    );
    if (yes == true) {
      _reportSession = null;
      _reporting?.bindSession(null);
      await auth.logout();
    }
  }

  @override
  void swipe(BuildContext c, int screen, double velocity) async {
    if (_settlements?.swipe(screen, velocity) == true) return;
    if (_captainMoney?.swipe(screen, velocity) == true) return;
    if (_promotions?.swipe(screen, velocity) == true) return;
    if (_zones?.swipe(screen, velocity) == true) return;
    if (_expenses?.swipe(screen, velocity) == true) return;
    if(_ownDocuments!=null&&screen==16){
      if(velocity<=-100&&_documentOffset+4<_documentKinds.length)_documentOffset+=4;
      if(velocity>=100)_documentOffset=(_documentOffset-4).clamp(0,_documentKinds.length);
      notifyListeners();return;
    }
    if(_support!=null&&(role=='rider'&&screen==59||role=='control'&&screen==19)){
      if(velocity.abs()>=100)await _support!.move(role=='rider'?2:3,velocity<0);
      return;
    }
    if(_audit!=null&&screen==24){
      if(velocity.abs()>=100){
        final x=_audit!;
        await (velocity<0?x.next():x.previous());
        if(x.error!=null&&_currentRoute(c))_notice(c,x.error!);
      }
      return;
    }
    if(role=='control'&&[8,67,68].contains(screen)){
      final x=_captains;
      if(x!=null&&velocity.abs()>=100&&_currentRoute(c)){
        await _readCaptains(c,screen==8?(velocity<0?x.nextDocuments:x.previousDocuments):
            (velocity<0?x.next:x.previous));
      }
      return;
    }
    if(role=='control'&&screen==5){
      if(velocity.abs()>=100&&_currentRoute(c)){
        final r=_reassign;
        if(r!=null)await _loadReassignment(c,velocity<0?r.next:r.previous);
      }
      return;
    }
    if(role=='control'&&screen==9){if(_currentRoute(c))await _lists?.swipe(c,velocity);return;}
    if(role=='control'&&[3,69].contains(screen)){
      final h=_controlTrips;
      if(h!=null&&velocity.abs()>=100&&_currentRoute(c)){
        if(screen==3){if(velocity<0)await h.next();else await h.previous();}
        else{
          final count=h.selected?.timeline.length??0;
          if(velocity<0&&_controlEventOffset+5<count)_controlEventOffset+=5;
          if(velocity>0)_controlEventOffset=(_controlEventOffset-5).clamp(0,count);
          notifyListeners();
        }
      }
      return;
    }

    if(role=='captain'&&screen==50&&_ratings!=null){
      if(velocity.abs()>=100&&_currentRoute(c)){
        if(velocity<0)await _ratings!.next();else await _ratings!.previous();
      }
      return;
    }

    if(_history!=null&&screen==_historyScreen){
      if(velocity.abs()>=100&&_currentRoute(c)){
        if(velocity<0)await _history!.next();
        else await _history!.previous();
      }
      return;
    }
    if (_wallet != null && screen == _walletHistoryScreen) {
      if (velocity.abs() < 100 || ModalRoute.of(c)?.isCurrent != true) return;
      if (velocity < 0) {
        await _wallet!.nextPage();
      } else {
        await _wallet!.previousPage();
      }
      return;
    }
    final inbox = _inbox;
    if (inbox != null && screen == _inboxScreen) {
      if (!_readSessionCurrent || velocity.abs() < 100 || inbox.busy ||
          ModalRoute.of(c)?.isCurrent != true) return;
      final session = _readSession;
      if (velocity < 0) {
        if (_noticeOffset + NoticeInboxSlots.pageSize >= inbox.items.length && inbox.hasMore) {
          await inbox.load(more: true);
        }
        if (!_readSessionCurrent || !identical(session, _readSession) ||
            !c.mounted || ModalRoute.of(c)?.isCurrent != true) return;
        if (_noticeOffset + NoticeInboxSlots.pageSize < inbox.items.length) {
          _noticeOffset += NoticeInboxSlots.pageSize;
        }
      } else {
        _noticeOffset = (_noticeOffset - NoticeInboxSlots.pageSize).clamp(0, inbox.items.length);
      }
      if (!_disposed) notifyListeners();
      return;
    }
    if (role != 'rider' || velocity.abs() < 100) return;
    if (screen == 21) {
      if (velocity < 0) {
        if (_savedOffset + 2 >= places.items.length &&
            places.nextCursor != null)
          await places.load(more: true);
        if (_savedOffset + 2 < places.items.length) _savedOffset += 2;
      } else {
        _savedOffset = (_savedOffset - 2).clamp(0, places.items.length);
      }
    } else if (screen == 29) {
      if (velocity < 0) {
        if (_resultOffset + 3 >= locations.items.length &&
            locations.nextCursor != null)
          await locations.search(_text('query'), more: true);
        if (_resultOffset + 3 < locations.items.length) _resultOffset += 3;
      } else {
        _resultOffset = (_resultOffset - 3).clamp(0, locations.items.length);
      }
    }
    if (!_disposed) notifyListeners();
  }

  @override
  Future<bool> activate(BuildContext c, int screen, ScreenAction action) async {
    if (auth.restoring || auth.busy || _operation) return true;
    final t = action.target;
    if (auth.session == null) {
      if (role == 'rider') {
        if (screen == 1 && t == 11) return false;
        if (screen == 11 && t == 12) {
          await _request(c);
          return true;
        }
        if (screen == 12 && t == 2) {
          await _verify(c);
          return true;
        }
        if (screen == 12 && t == null) {
          auth.changePhone();
          field('otp').clear();
          return false;
        }
        if (screen == 49 && t == 12) {
          _go(c, 12, replace: true);
          return true;
        }
        if (screen == 49 && t == 11) {
          auth.changePhone();
          _go(c, 11, replace: true);
          return true;
        }
      } else if (_joining != null && screen == 44 && t == 23) {
        _notice(c, 'أدخل رقم هاتفك ثم رمز التحقق، وسنكمل تسجيلك بعدها');
        return true;
      } else if (role == 'captain' && screen == 44 && t == 1) {
        if (auth.challenge == null) {
          await _request(c);
        } else {
          await _verify(c);
        }
        return true;
      } else if (role == 'control' && screen == 38 && t == 1) {
        if (!_adminOtp) {
          if (!_text('admin-email').contains('@') ||
              field('admin-secret').text.isEmpty) {
            _notice(c, 'أدخل البريد وكلمة المرور');
            return true;
          }
          final code = _text('admin-secret').toUpperCase();
          if (staffActivationCode.hasMatch(code)) {
            await showDialog<void>(context: c, barrierDismissible: false,
                builder: (_) => StaffActivationDialog(dependencies.api, _text('admin-email'), code));
            if (!_disposed) field('admin-secret').clear();
            return true;
          }
          _adminPassword = field('admin-secret').text;
          field('admin-secret').clear();
          _adminOtp = true;
          notifyListeners();
          return true;
        }
        if (!RegExp(r'^[0-9]{6}$').hasMatch(_text('admin-secret'))) {
          _notice(c, 'أدخل رمز المصادقة');
          return true;
        }
        await auth.adminLogin(
          _text('admin-email'),
          _adminPassword!,
          _text('admin-secret'),
        );
        if (c.mounted && auth.session == null) {
          _adminOtp = false;
          _adminPassword = null;
          field('admin-secret').clear();
          notifyListeners();
          _notice(c, auth.error ?? 'تعذّر تسجيل الدخول');
        }
        return true;
      }
      if (t == null) {
        if (role == 'control' && _adminOtp) {
          _adminOtp = false;
          _adminPassword = null;
          field('admin-secret').clear();
          notifyListeners();
          return true;
        }
        return false;
      }
      _notice(c, 'هذه العملية غير متاحة بعد');
      return true;
    }
    if (role == 'control' && _reporting != null && await _activateReports(c, screen, action)) return true;
    if(role=='control'&&screen==1&&t==3&&dependencies.enableControlTripRead){return false;}
    if (_riderMoney != null) { if (await _riderMoney!.activate(c, screen, action) case final handled?) return handled; }
    if (_captainMoney != null) { if (await _captainMoney!.activate(c, screen, action) case final handled?) return handled; }
    if (_risk != null) { if (await _risk!.activate(c, screen, action) case final handled?) return handled; }
    if (_serviceSettings != null) { if (await _serviceSettings!.activate(c, screen, action) case final handled?) return handled; }
    if (_controlMoney != null) { if (await _controlMoney!.activate(c, screen, action) case final handled?) return handled; }
    if (await _settlements?.activate(c, screen, action) case final handled?) return handled;
    if (await _promotions?.activate(c, screen, action) case final handled?) return handled;
    if (_notices != null) { if (await _notices!.activate(c, screen, action) case final handled?) return handled; }
    if (_zones != null) { if (await _zones!.activate(c, screen, action) case final handled?) return handled; }
    if (await _expenses?.activate(c, screen, action) case final handled?) return handled;
    if (await _activateHomeward(c, screen, action) case final handled?) return handled;
    if (await _activateSystem(c, screen, action) case final handled?) return handled;
    if (await _activateRules(c, screen, action) case final handled?) return handled;
    if (await _activatePrivacy(c, screen, action) case final handled?) return handled;
    if (_lists != null) {
      final handled = await _lists!.activate(c, screen, action);
      if (handled != null) return handled;
    }
    if (_safetyScreens != null) {
      final handled = await _safetyScreens!.activate(c, screen, action);
      if (handled != null) return handled;
    }
    if(_support!=null&&t!=null){
      final opens=switch(role){'rider'=>t==41,'captain'=>t==17,_=>t==19&&screen==26};
      if(opens)return false;
      if(role=='captain'&&screen==30&&t==27){
        _beginSupport('trip',_historyViewing?_history?.selected:_cashBooking?.trip);
        return false;
      }
      final own=switch(role){'rider'=>const[41,54,59],'captain'=>const[17,27,35,46],_=>const[19,41,64]};
      if(own.contains(screen))return _activateSupport(c,screen,action);
    }
    if(_joining!=null&&role=='captain'){
      if(screen==15&&t==25)return false;
      if([23,24,25].contains(screen)&&t!=null)return _activateJoining(c,screen,action);
    }
    if(_ownDocuments!=null){
      if(screen==15&&t==16)return false;
      if([16,34,36,37].contains(screen))return _activateOwnDocuments(c,screen,action);
    }
    if(_review!=null&&[8,57].contains(screen)&&t!=null){
      final r=_review!;
      if(r.busy)return true;
      if(screen==57){await _rejectDocument(c);return true;}
      if(t==49){await _approveDocuments(c);return true;}
      if(t==57){
        if(r.target!=null)return false;
        _notice(c,r.canDecide?'افتح ملف الوثيقة المراد رفضها أولًا':'رفض الوثائق خارج صلاحياتك');return true;
      }
      final rows=_captains!.documents,index=int.tryParse(action.id.split('-').last)??-1;
      if(index>=0&&index<rows.length&&action.label==(dependencies.documentKindLabels[rows[index].kind]??rows[index].kind))
        await _openDocumentFile(c,rows[index]);
      return true;
    }
    if(_staff!=null){
      if(screen==26&&(t==23||t==24)||screen==75&&t==24)return false;
      if(screen==24&&t==75){
        final rows=_audit!.rows,index=_auditRows[action.id]??-1;
        if(index<0||index>=rows.length||!_audit!.canOpen)return true;
        _audit!.select(rows[index]);
        return false;
      }
      if(screen==75&&action.id.startsWith('control-75-value')){
        final d=_audit!.detail;
        if(d!=null)await showDialog<void>(context:c,builder:(dialog)=>Directionality(textDirection:TextDirection.rtl,child:AlertDialog(
          scrollable:true,title:Text(auditAction(d.event.action)),
          content:SelectableText('قبل:\n${d.previousValue??'—'}\n\nبعد:\n${d.newValue??'—'}'),
          actions:[TextButton(onPressed:()=>Navigator.pop(dialog),child:const Text('إغلاق'))])));
        return true;
      }
      if([23,35,44].contains(screen)&&t!=null)return _activateStaff(c,screen,action);
    }
    if(_account!=null&&(screen==39||screen==48)&&t!=null)return _activateAccount(c,screen,action);
    if(_account!=null&&screen==55&&t==24&&_audit==null){_notice(c,'سجل التدقيق غير متاح');return true;}
    if(role=='control'&&_captains!=null){
      final x=_captains!;
      if(_captainScreens.contains(screen)){
        if(screen==6&&(t==67||t==39&&_account!=null&&x.canList)){
          _suspendedList=t==39;
          _go(c,67);return true;
        }
        if(t==null||screen==6&&t==68)return false;
        if(screen==7&&t==39&&x.selected!=null&&_account?.mayChange('captain')==true){
          if(!const{'approved','pending','suspended'}.contains(x.selected!.status))return true;
          _account!.begin(x.selected!);field('control-account-notes').clear();return false;
        }
        final index=_captainRows[action.id];
        if(index!=null){
          final row=_captainAt(index);
          return row==null||action.label!=_captainName(row)||!x.select(row);
        }
        if(screen==7&&t==8&&x.selected!=null&&x.canReadDocuments)return false;
        if(screen==8){_notice(c,'قرار الوثائق يتطلب عرض الملف، وهو غير متاح بعد');return true;}
      }
    }
    if(role=='control'&&[3,4,5,40,62,69].contains(screen)){
      if(t==null)return false;
      final h=_controlTrips;
      if(screen==3){
        final index=_controlTripRows[action.id],row=index==null?null:_controlTripAt(index);
        if(row!=null&&action.label==_controlTripTitle(row))await _openControlTrip(c,row);
      }else if(screen==5){
        final r=_reassign;
        if(r==null)return true;
        if(action.selection!=null){
          final index=int.tryParse(action.id.split('-').last)??-1;
          if(!r.canChoose||index<0||index>=r.rows.length||action.selection!='candidate-${r.epoch}')return true;
          r.choose(r.rows[index]);
          return false;
        }
        await _submitReassignment(c);
      }else if(screen==40&&action.id==_cancelRow){
        final trip=h?.selected;
        if(trip!=null)await _chooseCancellation(c,trip);
      }else if(screen==40&&action.id==_proceed&&_operatorCancel?.quoteFor(h?.selected)!=null){
        await _confirmCancellation(c,h!.selected!);
      }else if(h?.selected!=null&&([4,40].contains(screen))&&
          (t==69||screen==4&&t==40||screen==40&&t==5&&_reassign?.eligible(h?.selected)==true)){
        await _openControlTripSection(c,t);
      }
      return true;
    }
    if (_wallet != null) {
      if (screen == _walletScreen) {
        final historyAction = role == 'rider' ? 'rider-07-fig-19:2016' : 'captain-09-fig-32:2706';
        if (action.id == historyAction && _wallet!.canRead) return false;
        if (t == null) { _wallet!.reset(); return false; }
        _notice(c, 'هذه العملية المالية غير متاحة بعد');
        return true;
      }
      if (screen == _walletHistoryScreen) {
        if (t == null) {
          // Returning to the existing balance screen must refresh, not display
          // a history snapshot as a balance.
          _wallet!.loadWallet();
          return false;
        }
        return true;
      }
      if (role == 'rider' && screen == 31 && action.id == 'rider-31-fig-19:1992') return false;
      if (role == 'captain' && screen == 8 && action.id == 'captain-08-local-2-9-190-677') return false;
    }
    if (_inboxSlots != null) {
      if (screen == _inboxScreen) {
        if (_inboxSlots!.handlesAction(action.id)) {
          final item = _inboxSlots!.noticeForAction(action.id, offset: _noticeOffset);
          if (_readSessionCurrent && item != null && action.label == item.title &&
              ModalRoute.of(c)?.isCurrent == true) {
            final session = _readSession;
            final ok = await _inbox!.markRead(item.id);
            if (_readSessionCurrent && identical(session, _readSession) && c.mounted &&
                ModalRoute.of(c)?.isCurrent == true) {
              _noticeOffset = 0;
              notifyListeners();
              if (!ok && _inbox!.error != null) _notice(c, _inbox!.error!);
            }
          }
          return true;
        }
        if (t == null) {
          _noticeOffset = 0;
          _inbox!.reset();
          return false;
        }
        return true;
      }
      if ((role == 'rider' && screen == 2 && action.id == 'rider-02-fig-32:2538') ||
          (role == 'captain' && screen == 15 && action.id == 'captain-15-fig-32:2712') ||
          (role == 'captain' && screen == 53 && action.id == 'captain-53-fig-32:2688') ||
          (role == 'captain' && screen == 1 && action.id == 'captain-01-fig-32:2672')) return false;
    }
    if (role == 'control') {
      if (screen == 26 && action.id == 'control-26-fig-19:2368') return false;
      if (screen == 6 && action.id == 'control-06-fig-19:2238') return false;
      if (screen == 11) {
        final index = const {
          'control-11-fig-32:2832': 0,
          'control-11-fig-32:2834': 1,
          'control-11-fig-32:2836': 2,
        }[action.id];
        if (index != null) {
          final category = _categoryAt(index);
          if (category != null && action.label == category.name &&
              _categories?.select(category.id) == true) {
            _categoryEdit!.begin(category);
            _fillCategory();
            _go(c, 59);
          }
          return true;
        }
        if (t == null) { _resetCategories(); return false; }
        return true;
      }
      if (screen == 59 && t != null) {
        return _activateCategory(c, action);
      }
      if (screen == 1 && action.id == 'control-01-fig-19:2431') return false;
      if (screen == 26 && action.id == 'control-26-fig-19:2374') return false;
      if (screen == 13 && t != null) {
        final index = const {
          'control-13-fig-19:2272': 0,
          'control-13-fig-19:2274': 1,
          'control-13-fig-19:2276': 2,
        }[action.id];
        if (index != null && _beginPricing(index)) {
          _go(c, 30);
        } else if (action.id == 'control-13-fig-19:2278') {
          await _editWaitingPrice(c);
        } else if (index == null && action.id != 'control-13-fig-32:2830') {
          _notice(c, 'افتح الفئة لتعديل معامل الذروة');
        } else if (index == null && [0, 1, 2].any(_beginPricing)) {
          _go(c, 58);
        } else {
          _notice(c, 'بيانات التسعير غير متاحة');
        }
        return true;
      }
      if ((screen == 30 || screen == 58) && t != null) return _activatePricing(c, screen, action);
      if (screen == 49 && (_pricingEdit?.item != null || _categoryEdit?.item != null)) {
        // Saved settings are reviewed on the refreshed pricing list.
        Navigator.of(c).pop();
        return true;
      }
    }
    if(_ratings!=null){
      if(screen==_ratingScreen){
        if(t==null){_leaveRating(c);return true;}
        await _submitRating(c);return true;
      }
      if(role=='rider'&&screen==9&&t==37){
        if(_openRating(c,_ratingCandidate))_go(c,37);
        return true;
      }
      if(role=='captain'&&((screen==53&&t==11)||(screen==11&&t==50)))return false;
    }
    if(_history!=null){
      if((role=='rider'&&screen==31&&t==26)||
          (role=='captain'&&[53,15].contains(screen)&&t==12)){
        // History is read-only and has an independent session fence.
        // Do not drop this navigation while startup recovery is in flight.
        // The actual journey controller remains untouched and continues to
        // gate every subsequent booking/offer mutation.
        return false;
      }
      if(screen==_historyScreen){
        if(t==null){_history!.reset();return false;}
        final index=_historyIndex(action);
        final row=index==null?null:_historyRow(index);
        if(row!=null&&action.label==_historyTitle(row))await _openHistory(c,row);
        return true;
      }
      if(_historyViewing&&screen==_historyDetailScreen){
        if(t==null)return false;
        if(role=='rider'&&t==56&&_history!.canReceipt){
          final ok=await _history!.loadReceipt();
          if(_currentRoute(c)){
            if(ok)_go(c,56);
            else _notice(c,_history!.error??'الإيصال غير متاح');
          }
        }else _notice(c,'الخدمة غير متاحة');
        return true;
      }
    }
    if (action.id == 'design-dashboard-refresh') {
      await _loadDashboard(c);
      return true;
    }
    if (action.id == 'design-logout') {
      await _confirmLogout(c);
      return true;
    }
    if (action.id == 'design-language' || action.id == 'design-push') {
      await _preference(c, language: action.id == 'design-language');
      return true;
    }
    if (role == 'rider') {
      final device=_devicePickup;
      if(device!=null&&((screen==3&&t==20&&_editor==null)||
          (screen==2&&t==30)||(screen==30&&t==2))) {
        await _beginDevicePickup(c);return true;
      }
      if(device!=null&&screen==20) {
        if(device.busy||_pickupMoving)return true;
        if(!identical(_pickupSession,auth.session)) {
          device.clear();_notice(c,'أعد تحديد نقطة الانطلاق');return true;
        }
        final displayed=device.candidate;
        if(displayed==null) {await _capturePickup(c);return true;}
        if(!device.confirm(displayed)){_notice(c,'تعذر تأكيد الموقع');return true;}
        final destination=_pickupDestination;
        _pickupDestination=null;_pickupSession=null;_clearPickupMap();
        if(destination!=null)await _loadFare(c,destination,replace:true);
        else _go(c,3,replace:true);
        return true;
      }
      if (screen == 13 && t == 8) {
        await _saveProfile(c, 8);
        return true;
      }
      if ([14, 15, 16].contains(screen) && t == null) {
        _editor = null;
        _editing = null;
        _address = null;
        _placeKind = null;
        return false;
      }
      if (screen == 3 && t == null && _editor != null) {
        return false;
      }
      if(device!=null&&((screen==3&&t==null&&_editor==null)||(screen==2&&t==3))) {
        device.clear();_pickupDestination=null;_pickupSession=null;_clearPickupMap();
      }
      if (screen == 3 && t == 29) {
        await _search(c);
        return true;
      }
      if (screen == 29 && t == 4) {
        final row = screen == 29 ? ((action.rect.top - 115) / 76).round() : 0;
        final selected = _result(row);
        if (selected == null) return true;
        if (_editor != null) {
          // Use provider-selected coordinates, never the static Figma map.
          _address = selected;
          notifyListeners();
          Navigator.of(
            c,
          ).popUntil((r) => r.settings.name == '/screen/$_editor' || r.isFirst);
        } else if (_fare != null) {
          await _loadFare(c, selected);
        } else {
          _notice(c, 'تم تحديد الوجهة، الحجز غير متاح بعد');
        }
        return true;
      }
      if (_cashBooking != null && screen == 22) {
        if (action.id == 'rider-22-local-2-None-20-115') {
          if (_cashBooking!.cash == null) _notice(c, 'الدفع النقدي غير متاح');
          return true;
        }
        if (action.id == 'rider-22-local-4-None-20-754') {
          if (_cashBooking!.confirmCash()) Navigator.of(c).pop();
          else _notice(c, 'تعذر التحقق من طريقة الدفع');
          return true;
        }
        if (action.id == 'rider-22-fig-19:2463') return false;
        _notice(c, 'هذه الطريقة غير متاحة'); return true;
      }
      if (_cashBooking != null && screen == 38) {
        final booking = _cashBooking!;
        if (t == 50) {
          if (!booking.cancellationUnresolved && !booking.canConfirmCancellation) {
            _notice(c,'اختر السبب وانتظر عرض رسوم صالح'); return true;
          }
          final ok = await booking.cancel();
          if (_currentRoute(c)) {
            if (ok && booking.trip?.status == 'cancelled') _go(c,50,replace:true);
            else if(ok && !booking.cancellationUnresolved && !booking.canRequestCancellation) {
              final next=_riderTripScreen();
              if(next!=null)_go(c,next,replace:true);
            } else _notice(c,booking.error ?? 'تعذر تأكيد الإلغاء');
          }
          return true;
        }
        if (t == null && !booking.cancellationUnresolved) { booking.resetCancellation(); return false; }
        return true;
      }
      if (_cashBooking != null && screen == 56) return action.id != 'rider-56-fig-32:2662';
      if (_cashBooking != null && [32,33,34,35,36,9,50].contains(screen)) {
        if (screen == 50 && t == 2 && ['cancelled','noShow'].contains(_cashBooking!.trip?.status)) {
          Navigator.of(c).pushNamedAndRemoveUntil('/screen/2',(r)=>false); return true;
        }
        if (_cashBooking!.cancellationUnresolved) { _go(c,38); return true; }
        if ([32,33].contains(screen) && t == 38 && _cashBooking!.canRequestCancellation && _cancelReasons.isNotEmpty) {
          _cashBooking!.resetCancellation(); _go(c,38); return true;
        }
        if (screen == 9 && t == 56 && _cashBooking!.trip?.status == 'completed') {
          final ok = await _cashBooking!.loadReceipt();
          if (_currentRoute(c)) {
            if (ok) _go(c,56);
            else _notice(c,_cashBooking!.error ?? 'الإيصال غير متاح');
          }
          return true;
        }
        if (screen == 34 && t == 35 && _cashBooking!.trip?.status == 'arrived') {
          _go(c, 35); return true;
        }
        if (screen == 35 && t == null) { _go(c, 34, replace: true); return true; }
        if ([32,33,35,36].contains(screen) && [33,34,36,37].contains(t)) {
          await _refreshTrip(c, screen); return true;
        }
        if (screen == 9 && t == null) return false;
        _notice(c, 'هذا الإجراء غير متاح بعد'); return true;
      }
      if (_fareSlots != null && [4, 5, 6].contains(screen)) {
        if (t == null) {
          if (_cashBooking?.unresolved == true) {
            _notice(c, 'أعد تأكيد الحجز للتحقق من نتيجة الطلب'); return true;
          }
          _clearFare(); return false;
        }
        if (_cashBooking != null && t == 22) {
          if (_cashBooking!.unresolved) {
            _notice(c, 'تحقق من نتيجة الحجز السابق أولاً'); return true;
          }
          _go(c, 22); return true;
        }
        if (_cashBooking != null && t == 32) {
          final booking = _cashBooking!;
          final desk = _promotions?.desk;
          bool success = false;
          if (booking.unresolved) {
            success = await booking.retryBooking();
          } else {
            final quote = _fareSlots!.quoteForScreen(screen);
            final pickup = _farePickup, destination = _fareDestination;
            if (quote == null || pickup == null || destination == null) {
              _notice(c, 'انتهت صلاحية العرض'); return true;
            }
            if (!booking.cashConfirmed) {
              _go(c, 22); return true;
            }
            // Never book at a price the rider has not seen.
            if (desk != null && !desk.checked(quote)) {
              final priced = await desk.price([quote]);
              if (_currentRoute(c)) _notice(c, priced ? 'راجع السعر بعد التحقق من الرمز ثم أكد الحجز' : desk.error ?? 'تعذر التحقق من رمز الخصم');
              return true;
            }
            final discount = desk?.discountFor(quote);
            success = await booking.book(quote,pickup,destination,couponCode:discount==null?null:desk!.code,couponDiscount:discount);
          }
          if (success || booking.couponRefused) desk?.forget();
          if (_currentRoute(c)) {
            final next = _riderTripScreen();
            if (success && next != null) {
              _devicePickup?.clear();
              _clearFare(); _go(c, next, replace: true);
            } else {
              _notice(c, booking.error ?? 'تعذر تأكيد الحجز');
            }
          }
          return true;
        }
        if ([4, 5, 6].contains(t)) {
          if (_cashBooking?.unresolved == true) {
            _notice(c, 'تحقق من نتيجة الحجز أولاً'); return true;
          }
          if (_fareSlots!.selectScreen(t!)) {
            _go(c, t, replace: true);
          } else {
            _notice(c, 'العرض غير متاح أو انتهت صلاحيته');
          }
          return true;
        }
        // No payment or booking call until TRP/FIN acceptance.
        _notice(c, 'الحجز والدفع غير متاحين بعد');
        return true;
      }
      if (_fareSlots != null && screen == 42) {
        if (t == null) { _clearFare(); return false; }
        if (t == 32 && _fareDestination != null) {
          await _loadFare(c, _fareDestination!, replace: true);
        } else if(t==20&&_devicePickup!=null&&_fareDestination!=null) {
          await _beginDevicePickup(c,destination:_fareDestination);
        } else {
          _notice(c, 'تغيير نقطة الانطلاق يتطلب تحديد الموقع');
        }
        return true;
      }
      if (screen == 21 && action.id.startsWith('design-saved-')) {
        final p = _saved(int.parse(action.id.split('-').last));
        if (p != null)
          _editPlace(
            c,
            p.kind == 'home'
                ? 14
                : p.kind == 'work'
                ? 15
                : 16,
            p,
          );
        return true;
      }
      if ([14, 15, 16].contains(screen) &&
          (t == 20 || action.id == 'design-select-address')) {
        if (action.id == 'design-select-address') {
          _go(c, 3);
          return true;
        }
        await _savePlace(c);
        return true;
      }
      if (screen == 3 && _editor != null && [14, 15].contains(t)) {
        final kind = t == 14 ? 'home' : 'work';
        final place = places.items.where((p) => p.kind == kind).firstOrNull;
        if (place != null) {
          _address = place.address;
          notifyListeners();
          Navigator.of(
            c,
          ).popUntil((r) => r.settings.name == '/screen/$_editor' || r.isFirst);
        } else {
          _notice(c, 'لا يوجد عنوان محفوظ');
        }
        return true;
      }
      if ([14, 15, 16].contains(t)) {
        final kind = t == 14
            ? 'home'
            : t == 15
            ? 'work'
            : 'other';
        final previous = kind == 'other'
            ? null
            : places.items.where((p) => p.kind == kind).firstOrNull;
        _editPlace(c, t!, previous);
        return true;
      }
      if (t == null) return false;
      if ([2, 3, 8, 10, 13, 21, 31, 47, 51].contains(t)) return false;
    } else if (role == 'captain') {
      if (_dispatch != null) {
        final d = _dispatch!;
        if (screen == 53 && t == 1) { _go(c,1,replace:true); return true; }

        if (screen == 1 && t == 2) { await _openOffer(c); return true; }
        if (screen == 2 && t == 3) { await _respondOffer(c,accept:true); return true; }
        if (screen == 2 && t == 52) {
          if (d.expired && !d.unresolved) _go(c,38,replace:true);
          else if (d.offer != null && !d.unresolved) { _rejectReason = null; _go(c,52); }
          return true;
        }
        if (screen == 52) {
          if (t == 1) { await _respondOffer(c,accept:false); return true; }
          final reason = const {
            'captain-52-local-2-None-20-120':'distance_too_far',
            'captain-52-local-3-None-20-196':'unavailable',
            'captain-52-local-4-None-20-272':'other',
          }[action.id];
          if (reason != null && !d.unresolved) { _rejectReason = reason; return false; }
          if (t == null && !d.unresolved) return false;
          return true;
        }
        if (screen == 38) {
          Navigator.of(c).pushNamedAndRemoveUntil('/screen/1',(r)=>false); return true;
        }
        if (screen == 3 && t == 4) { await _captainTransition(c,'arrive'); return true; }
        if(screen==4&&t==31&&dependencies.enableReportedNoShow&&
            d.trip?.status=='arrived'&&!d.busy&&(!d.unresolved||d.pendingKind=='noShow')){
          _go(c,31);return true;
        }
        if(screen==31){
          if(t==null&&!d.busy&&!d.unresolved)return false;
          if(t==1&&dependencies.enableReportedNoShow&&d.trip?.status=='arrived')
            await _captainTransition(c,'noShow');
          return true;
        }
        if (screen == 4 && t == 5 && d.trip?.status == 'arrived' && !d.unresolved) {
          _go(c,5,replace:true); return true;
        }
        if (screen == 5 && t == 6) { await _captainTransition(c,'start'); return true; }
        if (screen == 5 && t == null && !d.unresolved) {
          field('trip-start-input').clear(); _go(c,4,replace:true); return true;
        }
        if (screen == 6 && t == 7) { await _captainTransition(c,'complete'); return true; }
        if (screen == 7 && t == 28) { await _captainTransition(c,'cash'); return true; }
        if ([2,3,4,5,6,7,52].contains(screen)) {
          _notice(c,'هذا الإجراء غير متاح'); return true;
        }
        if ([1,21].contains(screen) && (d.unresolved || d.trip != null) && [21,1].contains(t)) {
          _notice(c,'تحقق من الرحلة الحالية أولاً'); return true;
        }
      }
      if (_duty != null && t != null) {
        if (screen == 21 && t == 47) {
          if (_duty!.data?.availability == 'break') { _go(c, 43); return true; }
          return false;
        }
        if (screen == 43 && t == 1) { await _setDuty(c, true); return true; }
        if (screen == 47) {
          if (_dispatch?.trip != null || _dispatch?.unresolved == true) { _notice(c, 'تحقق من الرحلة الحالية أولاً'); return true; }
          if (_duty!.busy || _dutyChanging) return true;
          if (action.id == 'break-minutes') {
            final minutes = await chooseFrom<int>(c, 'مدة الاستراحة', [for (final m in _breakLengths) (m, '$m دقيقة')]);
            if (minutes != null && !_disposed) { _breakMinutes = minutes; notifyListeners(); }
          } else if (action.id == 'break-resume') {
            final automatic = await chooseFrom<bool>(c, 'استئناف العمل', const [(false, 'يدوي — أعود عندما أضغط استئناف العمل'), (true, 'تلقائي — أعود عند انتهاء المدة، ويبقى الموقع مفعلًا')]);
            if (automatic != null && !_disposed) { _breakAutomatic = automatic; notifyListeners(); }
          } else {
            await _startBreak(c);
          }
          return true;
        }
      }
      if (_duty != null && screen == 1 && t == 21) {
        await _setDuty(c, false); return true;
      }
      if (_duty != null && screen == 21 && t == 1) {
        await _setDuty(c, true); return true;
      }
      if (_duty != null && [1,21].contains(screen) && t == 8) return false;
      if (screen == 45 && t == 15) {
        await _saveProfile(c, 15);
        return true;
      }
      if (t == null || [15, 20, 21, 45, 53].contains(t)) return false;
    } else if (role == 'control' && t == null) {
      return false;
    }
    // Never allow a preview button to fake a booking, payment, approval or
    // availability mutation while the corresponding backend is unfinished.
    _notice(c, 'هذه العملية غير متاحة بعد');
    return true;
  }

  Future<void> _saveProfile(BuildContext c, int target) async {
    if (profile.busy) return;
    if (!_profileLoaded ||
        profile.profile == null ||
        _text('name').length < 2) {
      _notice(c, 'أدخل الاسم بعد تحميل البيانات');
      return;
    }
    final epoch = _epoch;
    final email = _text('email');
    final emergency = _text('emergency');
    if (email.isNotEmpty && !email.contains('@')) {
      _notice(c, 'أدخل بريدًا صحيحًا');
      return;
    }
    final normalized = emergency.isEmpty ? null : _normalizePhone(emergency);
    if (emergency.isNotEmpty && normalized == null) {
      _notice(c, 'أدخل رقم طوارئ صحيح');
      return;
    }
    if (await profile.save(
          _text('name'),
          email.isEmpty ? null : email,
          normalized,
        ) &&
        _live(c, epoch)) {
      _notice(c, 'تم حفظ البيانات');
      _go(c, target, replace: true);
    } else if (_live(c, epoch)) {
      _notice(c, profile.error ?? 'تعذّر الحفظ');
    }
  }

  @override
  void dispose() {
    _disposed = true;
    _breakTimer?.cancel();
    ++_pollEpoch;_tripPollTimer?.cancel();_pollRoutes.clear();
    _clearTracking();
    if(dependencies.tripPollInterval!=null)WidgetsBinding.instance.removeObserver(this);
    auth.removeListener(_syncFareSession);
    _fare?.removeListener(_changed);
    _fare?.dispose();
    _devicePickup?.removeListener(_changed);
    _devicePickup?.dispose();
    _controlPricing?.removeListener(_changed);
    _controlPricing?.dispose();
    _pricingEdit?.removeListener(_changed);
    _pricingEdit?.dispose();
    _categoryEdit?.removeListener(_changed);
    _categoryEdit?.dispose();
    _safety?.removeListener(_changed);
    _safety?.dispose();
    _fleetSummary?.removeListener(_changed);
    _fleetSummary?.dispose();
    _cashBooking?.removeListener(_changed);
    _cashBooking?.dispose();
    _ratings?.removeListener(_changed);
    _ratings?.dispose();
    _operatorCancel?.removeListener(_changed);
    _operatorCancel?.dispose();
    _reassign?.removeListener(_changed);
    _reassign?.dispose();
    _system?.removeListener(_changed);
    _system?.dispose();
    _rules?.removeListener(_changed);
    _rules?.dispose();
    _privacy?.removeListener(_changed);
    _privacy?.dispose();
    _riders?.removeListener(_changed);
    _riders?.dispose();
    _account?.removeListener(_changed);
    _account?.dispose();
    _captains?.removeListener(_changed);
    _captains?.dispose();
    _review?.removeListener(_changed);
    _review?.dispose();
    _support?.removeListener(_changed);
    _support?.dispose();
    _staff?.removeListener(_changed);
    _staff?.dispose();
    _audit?.removeListener(_changed);
    _audit?.dispose();
    _joining?.removeListener(_changed);
    _joining?.dispose();
    _ownDocuments?.removeListener(_changed);
    _ownDocuments?.dispose();
    _controlTrips?.removeListener(_changed);
    _controlTrips?.dispose();
    _history?.removeListener(_changed);
    _history?.dispose();
    _gps?.removeListener(_changed);
    _gps?.dispose();
    _dispatch?.removeListener(_changed);
    _dispatch?.removeListener(_watchTripMoney);
    _dispatch?.dispose();
    _duty?.removeListener(_changed);
    _duty?.dispose();
    _cashEarnings?.removeListener(_changed);
    _cashEarnings?.dispose();
    _wallet?.removeListener(_changed);
    _wallet?.dispose();
    for (final desk in [_riderMoney?.desk, _captainMoney?.desk, _controlMoney?.desk, _serviceSettings?.desk, _risk?.desk].nonNulls) { desk.removeListener(_changed); desk.dispose(); }
    _settlements?.desk.removeListener(_changed);
    _settlements?.desk.dispose();
    if (_notices case final n?) n.x..removeListener(_changed)..dispose();
    if (_zones case final z?) { z.dispose(); z.desk..removeListener(_changed)..dispose(); z.edit..removeListener(_changed)..dispose(); }
    _promotions?.desk.removeListener(_changed);
    _promotions?.desk.dispose();
    _expenses?.desk.removeListener(_changed);
    _expenses?.desk.dispose();
    _insight?.removeListener(_changed);
    _insight?.dispose();
    auth.removeListener(_syncReadSessions);
    _inbox?.removeListener(_changed);
    _inbox?.dispose();
    _categories?.removeListener(_changed);
    _categories?.dispose();
    auth.removeListener(_syncReportSession);
    _reporting?.removeListener(_changed);
    _reporting?.dispose();
    for (final c in [auth, profile, places, locations]) {
      c.removeListener(_changed);
    }
    for (final c in _fields.values) {
      c.dispose();
    }
    profile.dispose();
    places.dispose();
    locations.dispose();
    super.dispose();
  }
}

/// The server needs a category and color that the original form does not show.
class _VehicleDetailsSheet extends StatefulWidget {
  const _VehicleDetailsSheet(this.categories,this.previous);
  final List<VehicleCategory> categories;
  final Vehicle? previous;
  @override
  State<_VehicleDetailsSheet> createState()=>_VehicleDetailsSheetState();
}
class _VehicleDetailsSheetState extends State<_VehicleDetailsSheet> {
  late final _color=TextEditingController(text:widget.previous?.color);
  late VehicleCategory? _category=widget.categories.where((c)=>c.id==widget.previous?.categoryId).firstOrNull??
      (widget.categories.length==1?widget.categories.single:null);
  @override
  void dispose(){_color.dispose();super.dispose();}
  @override
  Widget build(BuildContext context)=>Directionality(textDirection:TextDirection.rtl,child:SafeArea(child:SingleChildScrollView(
    padding:EdgeInsets.fromLTRB(20,20,20,20+MediaQuery.viewInsetsOf(context).bottom),
    child:Column(mainAxisSize:MainAxisSize.min,children:[
      for(final c in widget.categories)ListTile(key:ValueKey('vehicle-category-${c.id}'),
        leading:Icon(c==_category?Icons.radio_button_checked:Icons.radio_button_off),
        title:Text(c.name),subtitle:Text('عدد المقاعد: ${c.seats}'),onTap:()=>setState(()=>_category=c)),
      TextField(key:const ValueKey('vehicle-color'),controller:_color,maxLength:64,
        decoration:const InputDecoration(labelText:'لون المركبة'),onChanged:(_)=>setState((){})),
      FilledButton(key:const ValueKey('vehicle-details-save'),
        onPressed:_category==null||_color.text.trim().isEmpty?null:()=>Navigator.pop(context,(_category!,_color.text.trim())),
        child:const Text('حفظ المركبة')),
    ]))));
}

/// The design draws a one-line box; longer text is written here.
class _MessageEditor extends StatefulWidget {
  const _MessageEditor(this.initial);
  final String initial;
  @override
  State<_MessageEditor> createState()=>_MessageEditorState();
}
class _MessageEditorState extends State<_MessageEditor> {
  late final _text=TextEditingController(text:widget.initial);
  @override
  void dispose(){_text.dispose();super.dispose();}
  @override
  Widget build(BuildContext context)=>Directionality(textDirection:TextDirection.rtl,child:AlertDialog(scrollable:true,
    content:TextField(key:const ValueKey('support-message-text'),controller:_text,autofocus:true,minLines:4,maxLines:8,maxLength:2000,
      decoration:const InputDecoration(hintText:'اكتب التفاصيل')),
    actions:[
      TextButton(onPressed:()=>Navigator.pop(context),child:const Text('إلغاء')),
      FilledButton(key:const ValueKey('support-message-save'),onPressed:()=>Navigator.pop(context,_text.text.trim()),child:const Text('تم')),
    ]));
}
