import '../../maps/map_screens.dart';
import '../../administration/presentation/risk_review_screens.dart';
import '../../administration/presentation/service_settings_screens.dart';
import '../../administration/risk_desk.dart';
import '../../administration/settings_desk.dart';
import '../../authentication/presentation/sign_in_screens.dart';
import '../../authentication/presentation/sign_out_screens.dart';
import '../../captains/captain_account_controller.dart';
import '../../captains/control_captains_controller.dart';
import '../../captains/document_review_controller.dart';
import '../../captains/presentation/account_screens.dart';
import '../../captains/presentation/control_captains_screens.dart';
import '../../captains/presentation/document_review_screens.dart';
import '../../dispatch/dispatch_rules_controller.dart';
import '../../dispatch/presentation/dispatch_rules_screens.dart';
import '../../dispatch/presentation/reassignment_screens.dart';
import '../../dispatch/trip_reassignment_controller.dart';
import '../../documents/document_picker.dart';
import '../../finance/presentation/control_settlement_screens.dart';
import '../../finance/presentation/finance_board_screens.dart';
import '../../finance/settlement_desk.dart';
import '../../fleet/application/category_edit_controller.dart';
import '../../fleet/application/fleet_summary_controller.dart';
import '../../fleet/application/scoped_categories.dart';
import '../../fleet/application/vehicle_category_controller.dart';
import '../../fleet/presentation/category_screens.dart';
import '../../geography/application/zone_desk.dart';
import '../../geography/data/service_catalog.dart';
import '../../geography/presentation/live_fleet_screens.dart';
import '../../geography/presentation/zone_screens.dart';
import '../../notifications/presentation/notice_watch.dart';
import '../../payments/payment_operations.dart';
import '../../payments/presentation/payment_day_screens.dart';
import '../../payments/presentation/payment_gateway_screens.dart';
import '../../payments/presentation/payment_review_screens.dart';
import '../../payments/presentation/reconciliation_screens.dart';
import '../../payments/presentation/refund_screens.dart';
import '../../payments/presentation/withdrawal_screens.dart';
import '../../pricing/application/control_pricing_controller.dart';
import '../../pricing/application/pricing_edit_controller.dart';
import '../../pricing/presentation/control_pricing_screens.dart';
import '../../promotions/presentation/control_promotion_screens.dart';
import '../../promotions/presentation/promotion_editor_screens.dart';
import '../../promotions/promotion_desk.dart';
import '../../reporting/application/reporting_controller.dart';
import '../../reporting/presentation/dashboard_screens.dart';
import '../../reporting/presentation/forecast_screens.dart';
import '../../reporting/presentation/report_export.dart';
import '../../reporting/presentation/report_screens.dart';
import '../../reporting/presentation/report_selection.dart';
import '../../riders/presentation/control_list_screens.dart';
import '../../riders/rider_directory.dart';
import '../../safety/presentation/incident_screens.dart';
import '../../safety/presentation/safety_alert_banner.dart';
import '../../safety/presentation/trip_contact.dart';
import '../../safety/safety_desk.dart';
import '../../shared/list_handoff.dart';
import '../../shell/done_screens.dart';
import '../../shell/path_screens.dart';
import '../../shell/refused_screens.dart';
import '../../shell/saved_screens.dart';
import '../../shell/screen_feature.dart';
import '../../shell/switched_off_slots.dart';
import '../../staff/audit_log_controller.dart';
import '../../staff/presentation/audit_screens.dart';
import '../../staff/presentation/staff_screens.dart';
import '../../staff/presentation/system_screens.dart';
import '../../staff/staff_access_controller.dart';
import '../../staff/system_controller.dart';
import '../../support/notice_composer.dart';
import '../../support/presentation/control_support_screens.dart';
import '../../support/presentation/notice_screens.dart';
import '../../trips/operator_cancellation_controller.dart';
import '../../trips/presentation/control_trip_screens.dart';
import '../../trips/presentation/operator_cancellation.dart';
import '../../trips/trip_history_controller.dart';
import '../../trips/staff_completion_controller.dart';
import 'app_composition.dart';

/// The 75 original control screens.
final class ControlComposition extends AppComposition {
  ControlComposition(super.dependencies, super.redraw) : super(role: 'control');

  late final _handoff = ListHandoff();
  late final _catalog = ServiceCatalog(() => auth.session == null ? null : dependencies.sessionApi(auth.session!));
  late final _captains = dependencies.enableControlCaptains
      ? shell.watch(ControlCaptainsController(auth, dependencies.sessionApi))
      : null;
  late final _account = _captains != null && dependencies.suspensionReasons.isNotEmpty
      ? shell.watch(CaptainAccountController(auth, dependencies.sessionApi, dependencies.suspensionReasons))
      : null;
  late final _trips = dependencies.enableControlTripRead
      ? shell.watch(TripHistoryController(auth, dependencies.sessionApi, 'control'))
      : null;
  late final _riders = dependencies.enableControlRiders
      ? shell.watch(RiderDirectory(auth, dependencies.sessionApi))
      : null;
  late final _support = dependencies.enableSupport ? shell.watch(dependencies.supportDesk()) : null;
  late final _staff = dependencies.enableStaffAccess
      ? shell.watch(StaffAccessController(auth, dependencies.sessionApi))
      : null;
  late final ControlCaptainsScreens _captainScreens;
  late final _fleet = shell.watch(FleetSummaryController(auth, dependencies.sessionApi));

  /// Every service is opened by a feature here, so an unknown press goes back.
  @override
  bool opens(int? target) => target == null;

  @override
  List<ScreenFeature> compose() {
    final d = dependencies;
    final selection = d.enableReportingDashboard
        ? ReportSelection(
            shell,
            shell.watch(
              ReportingController(
                d.api,
                initialSession: auth.busy ? null : auth.session,
                sessionChanges: d.sessionChanges,
                artifactTransport: d.reportFiles(),
              ),
            ),
          )
        : null;
    final settlements = d.enableSettlements ? shell.watch(SettlementDesk(auth, d.sessionApi)) : null;
    return [
      SignInScreens(shell, d.api),
      SignOutScreens(shell, beforeSignOut: selection?.close),
      ..._reports(selection),
      ..._money(settlements),
      ..._administration(),
      ..._people(settlements),
      ..._journeys(),
      ..._services(),
      const SavedScreens(),
      DoneScreens(shell, hasAudit: d.enableStaffAccess),
      RefusedScreens(shell, showsRole: () => _staff?.canView == true),
      NoticeWatch(shell, d.sessionApi, gate, onAccess: d.renewSession),
      const SwitchedOffSlots(),
      PathScreens(shell, showsSuspended: () => _captainScreens.showsSuspended),
    ];
  }

  List<ScreenFeature> _reports(ReportSelection? selection) {
    final export = selection == null
        ? null
        : ReportExport(
            shell,
            selection,
            interval: dependencies.documentScanInterval,
            save: dependencies.saveFile,
            pdfPages: dependencies.pdfPages,
          );
    return [
      DashboardScreens(shell, selection, opensAlerts: dependencies.enableSupport),
      if (selection != null) ForecastScreens(shell, selection),
      ?export,
      ReportScreens(shell, _catalog, selection: selection, export: export),
    ];
  }

  List<ScreenFeature> _money(SettlementDesk? settlements) {
    final d = dependencies, client = d.sessionApi;
    return [
      if (d.enableRiskReviews) RiskReviewScreens(shell, shell.watch(RiskDesk(auth, client))),
      if (d.enableServiceSettings) ServiceSettingsScreens(shell, shell.watch(SettingsDesk(auth, client))),
      if (d.enablePayments) ..._payments(),
      if (settlements != null) ...[
        FinanceBoardScreens(shell, settlements),
        ControlSettlementScreens(shell, settlements, captain: () => _captains?.selected),
      ],
      if (d.enablePromotions) ..._promotions(),
    ];
  }

  /// Every decision about money passes the same review before it is sent.
  List<ScreenFeature> _payments() {
    final desk = shell.watch(PaymentOperations(auth, dependencies.sessionApi));
    final reviews = PaymentReviewScreens(shell, desk);
    final matching = ReconciliationScreens(shell, desk, reviews);
    return [
      reviews,
      PaymentDayScreens(shell, desk, matching),
      RefundScreens(shell, desk, reviews, matching),
      WithdrawalScreens(shell, desk, reviews),
      matching,
      PaymentGatewayScreens(shell, desk),
    ];
  }

  List<ScreenFeature> _promotions() {
    final desk = shell.watch(PromotionDesk(auth, dependencies.sessionApi));
    final editor = PromotionEditorScreens(shell, desk);
    return [ControlPromotionScreens(shell, desk, editor), editor];
  }

  List<ScreenFeature> _administration() {
    final d = dependencies, client = d.sessionApi;
    return [
      if (d.enableNotices) NoticeScreens(shell, shell.watch(NoticeComposer(auth, client))),
      ..._zonesAndPrices(),
      if (d.enableSystemMonitoring) SystemScreens(shell, shell.watch(SystemController(auth, client))),
      if (d.enableDispatchRules) DispatchRulesScreens(shell, shell.watch(DispatchRulesController(auth, client))),
    ];
  }

  /// A zone opens its own prices, and a price names the zone it is for.
  List<ScreenFeature> _zonesAndPrices() {
    final d = dependencies, client = d.sessionApi;
    final desk = d.enableZones ? shell.watch(ZoneDesk(auth, client)) : null;
    final prices = ControlPricingScreens(
      shell,
      shell.watch(ControlPricingController(d.api, auth, d.controlPricingScope)),
      shell.watch(PricingEditController(auth, client)),
      zoneName: (id) => desk?.entries?.where((e) => e.zone?.id == id).firstOrNull?.zone?.name,
      categories: _categories,
    );
    return [
      if (desk != null) ...[
        if (d.streetMap)
          MapScreens(shell, {'control-fleet-map-02': () => zonesScene(desk.fleet?.zones, captains: true)}),
        LiveFleetScreens(shell, desk),
        ZoneScreens(
          shell,
          desk,
          shell.watch(ZoneEditController(auth, client)),
          openPrices: d.controlPricingScope == null ? null : prices.openZone,
        ),
      ],
      prices,
    ];
  }

  List<ScreenFeature> _people(SettlementDesk? settlements) {
    final d = dependencies, client = d.sessionApi, support = _support;
    final reviews = d.enableControlCaptains && d.enableDocumentReview
        ? shell.watch(DocumentReviewController(auth, client, d.privateFiles, d.documentRejectionReasons))
        : null;
    final supportScreens = support == null
        ? null
        : ControlSupportScreens(
            shell,
            support,
            DocumentPicker(shell, d.documentImages ?? ({required camera}) async => null),
            dial: d.dial,
            handoff: _handoff,
          );
    return [
      if (d.enableControlRiders || d.enableControlTripRead || d.enableControlCaptains)
        ControlListScreens(
          shell,
          _handoff,
          _catalog,
          gate: gate,
          mayReadTickets: () => support?.may('listTickets') == true,
          riders: _riders,
          trips: _trips,
          captains: _captains,
          account: _account,
        ),
      if (d.enableSafety) _safety(),
      ?supportScreens,
      DocumentReviewScreens(shell, _captains, reviews, kinds: d.documentKindLabels),
      if (d.enableStaffAccess) ...[
        AuditScreens(
          shell,
          shell.watch(AuditLogController(auth, client)),
          words: {
            ...d.reassignmentReasons,
            ...d.suspensionReasons,
            ...d.documentRejectionReasons,
            ...d.documentKindLabels,
          },
        ),
        StaffScreens(shell, _staff!),
      ],
      AccountScreens(
        shell,
        _account,
        captains: _captains,
        onCustomerChanged: (id) => _riders?.open(id),
      ),
      _captainScreens = ControlCaptainsScreens(
        shell,
        _handoff,
        kinds: d.documentKindLabels,
        captains: _captains,
        account: _account,
        review: reviews,
        fleet: _fleet,
        showsStatement: settlements == null ? null : () => settlements.canList,
      ),
    ];
  }

  ScreenFeature _safety() {
    final d = dependencies;
    final desk = shell.watch(SafetyDesk(auth, d.sessionApi, alertInterval: d.safetyAlertInterval));
    SafetyAlertBanner(shell, desk);
    return IncidentScreens(
      shell,
      desk,
      TripContact(shell, desk, trip: () => _trips?.selected, dial: d.dial),
      openLink: d.openLink,
    );
  }

  List<ScreenFeature> _journeys() {
    final d = dependencies, client = d.sessionApi, trips = _trips;
    final reassign = trips != null && d.enableControlReassignment
        ? shell.watch(TripReassignmentController(auth, client, d.reassignmentReasons))
        : null;
    final cancel = trips != null && d.enableControlCancellation
        ? shell.watch(OperatorCancellationController(auth, client, d.operatorCancellationReasons))
        : null;
    return [
      if (d.streetMap) MapScreens(shell, {'control-trip-map-04': () => tripScene(trips?.selected)}),
      ReassignmentScreens(shell, trips, reassign),
      ControlTripScreens(
        shell,
        _handoff,
        trips,
        cancellation: cancel == null ? null : OperatorCancellation(shell, trips!, cancel),
        completion: trips == null ? null : shell.watch(StaffCompletionController(auth, client)),
        mayReassign: (trip) => reassign?.eligible(trip) == true,
        safety: d.enableSafety,
      ),
    ];
  }

  late final _categories = ScopedCategories(
    shell.watch(VehicleCategoryController(dependencies.api, sessionChanges: dependencies.sessionChanges)),
    gate,
    dependencies.controlPricingScope,
    redraw: shell.redraw,
  );

  List<ScreenFeature> _services() {
    final d = dependencies;
    return [
      CategoryScreens(
        shell,
        _categories,
        shell.watch(CategoryEditController(auth, d.sessionApi)),
        _fleet,
        showsExpired: () => _captains?.canList == true,
      ),
    ];
  }
}
