import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// The six switches of the original permissions screen, in its order. Each one
/// stands for the exact server permissions it needs.
const staffPermissionGroups=<List<String>>[
  ['trp-01.listTrips','trp-01.getTrip','map-01.getTripLocation','map-01.getTripRoute','trp-02.getReceipt','map-01.getFleetSnapshot','saf-01.createTripContact'],
  ['dsp-01.listDispatchCandidates','dsp-01.reassignTrip'],
  ['prc-01.listPricing','prc-01.updatePricing','prc-01.requestPricingApproval','eng-01.listPromotions','eng-01.createPromotion','eng-01.updatePromotion',
    'map-01.listZones','map-01.createZone','map-01.updateZone','map-01.requestZoneApproval','map-01.listZoneRequests'],
  ['pay-02.listPayments','pay-02.getPayment','pay-02.getPaymentReceipt','pay-02.getPaymentOperationsSummary','pay-02.createRefund','pay-02.listRefunds','pay-02.decideRefund',
   'pay-02.listPaymentProviders','pay-02.getPaymentProvider','fin-01.listWithdrawals','fin-01.getWithdrawal','fin-01.decideWithdrawal','fin-01.listReconciliations','fin-01.getReconciliation','fin-01.decideReconciliation',
   'pay-02.listFraudReviews','pay-02.getFraudReview','pay-02.decideFraudReview','adm-02.listSettings','adm-02.updateSetting','pay-01.getRiderWallet',
   'fin-01.getFinancialDashboard','fin-01.listSettlements','fin-01.getSettlement','fin-01.requestSettlementApproval','fin-01.decideSettlement','id-02.listApprovals','id-02.getApproval','id-02.decideApproval'],
  ['adm-01.getDashboard','adm-01.getAnalyticsSummary','adm-01.getDemandForecast','adm-01.getTripReport','adm-01.getRevenueReport',
    'adm-01.getCaptainReport','adm-01.getRiderReport','adm-01.getPaymentReport','adm-01.queryReport'],
  ['eng-02.previewNotification','eng-02.sendNotification','cap-01.listCaptains','cap-01.getCaptainById','cap-01.listCaptainDocuments','cap-01.reviewDocument','cap-01.reviewCaptain',
    'cap-01.getFleetManagementSummary','cap-01.getVehicleFleetSummary','cap-02.reviewVehicle','cap-02.listCategories','cap-02.updateCategory','cap-02.requestCategoryApproval','eng-02.getAttachmentAccess','cus-01.listRiders','cus-01.getRider','id-02.changeRiderAccount','id-02.changeCaptainAccount'],
];

/// Staff roles, members and one new-account draft for the signed-in administrator.
/// The server decides what may be changed; nothing is assumed saved before it replies.
final class StaffAccessController extends ChangeNotifier {
  StaffAccessController(this.auth,this.client):_session=auth.session{auth.addListener(_sessionChanged);}
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed=false,busy=false,loaded=false;
  int _generation=0;
  String? error,_createKey,_createBody;
  /// What the last change of a member did, shown where it was asked.
  String? note;
  void tell(String text){note=text;error=null;notifyListeners();}
  List<StaffRole> _roles=const [];
  List<Staff> _members=const [];
  List<City> _cities=const [];
  StaffRole? _selected,_draftRole;
  City? _draftCity;
  Set<String> _permissions=const {};

  bool _may(List<String> needed)=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&identical(_session,auth.session)&&
      _session!.role=='control'&&needed.every(_session!.permissions.contains);
  bool get live=>_may(const []);
  bool get canView=>_may(const ['id-02.listStaffRoles','id-02.listStaff','cus-02.listCities']);
  bool get canCreate=>_may(const ['id-02.createStaff']);
  bool get canUpdate=>_may(const ['id-02.updateStaff']);
  bool get canEditRole=>_may(const ['id-02.updateStaffRole']);
  List<StaffRole> get roles=>live?_roles:const [];
  List<City> get cities=>live?_cities:const [];
  StaffRole? get selected=>live?_selected:null;
  StaffRole? get draftRole=>live?_draftRole:null;
  City? get draftCity=>live?_draftCity:null;
  /// The first role is the owner's: it is managed from the server console.
  bool isOwner(StaffRole role)=>_roles.isNotEmpty&&_roles.first.id==role.id;
  List<Staff> membersOf(StaffRole role)=>live?_members.where((m)=>m.roleId==role.id).toList():const [];
  bool isSelf(Staff member)=>member.id==_session?.actorId;
  String cityName(Staff member)=>member.cityId==null?'كل المدن':
      _cities.where((c)=>c.id==member.cityId).firstOrNull?.name??'مدينة غير متاحة';

  /// null: only part of the group is allowed.
  bool? allowed(int group){
    final ids=staffPermissionGroups[group],count=ids.where(_permissions.contains).length;
    return count==0?false:count==ids.length?true:null;
  }
  bool get changed=>_selected!=null&&!setEquals(_permissions,_selected!.permissions.toSet());

  Future<bool> load()=>_run((api,current)async{
    if(!canView)throw const FormatException('إدارة الموظفين خارج صلاحياتك');
    final roles=await _all((c)async{final p=await api.listStaffRoles(cursor:c,limit:100);return(p.items,p.nextCursor);},current);
    final members=await _all((c)async{final p=await api.listStaff(cursor:c,limit:100);return(p.items,p.nextCursor);},current);
    final cities=await _all((c)async{final p=await api.listCities(cursor:c,limit:100);return(p.items,p.nextCursor);},current);
    if(!current())return;
    _roles=List.unmodifiable(roles);_members=List.unmodifiable(members);
    _cities=List.unmodifiable(cities.where((c)=>c.enabled));
    final id=_selected?.id;
    _selected=_roles.where((r)=>r.id==id).firstOrNull;
    _permissions=_selected?.permissions.toSet()??const {};
    if(_cities.length==1)_draftCity=_cities.single;
    loaded=true;
  });
  Future<List<T>> _all<T>(Future<(List<T>,String?)> Function(String?) read,bool Function() current)async{
    final rows=<T>[];String? cursor;
    do{final (items,next)=await read(cursor);rows.addAll(items);cursor=next;}while(cursor!=null&&rows.length<2000&&current());
    return rows;
  }

  void select(StaffRole role){
    if(busy||!_roles.contains(role))return;
    _selected=role;_permissions=role.permissions.toSet();error=null;notifyListeners();
  }
  void toggle(int group){
    final role=selected;
    if(busy||role==null||isOwner(role)||!canEditRole)return;
    final next={..._permissions};
    if(allowed(group)==true){next.removeAll(staffPermissionGroups[group]);}else{next.addAll(staffPermissionGroups[group]);}
    _permissions=next;notifyListeners();
  }
  Future<bool> saveRole(){
    final role=selected;
    return _run((api,current)async{
      if(role==null)return;
      final saved=await api.updateStaffRole(id:role.id,ifMatch:'"${role.version}"',
          body:StaffRoleInput(name:role.name,permissions:_permissions.toList()..sort()));
      if(!current())return;
      if(saved.id!=role.id||saved.version<=role.version)throw const FormatException('Invalid role');
      _roles=List.unmodifiable([for(final r in _roles)r.id==saved.id?saved:r]);
      _selected=saved;_permissions=saved.permissions.toSet();
    });
  }

  void chooseRole(StaffRole role){if(!busy&&!isOwner(role)){_draftRole=role;notifyListeners();}}
  void chooseCity(City city){if(!busy){_draftCity=city;notifyListeners();}}
  Future<Staff?> create(String name,String email)async{
    final role=draftRole,city=draftCity;
    if(role==null||city==null)return null;
    Staff? created;
    await _run((api,current)async{
      final body=StaffInput(name:name.trim(),email:email.trim().toLowerCase(),roleId:role.id,cityId:city.id);
      final text=[body.name,body.email,body.roleId,body.cityId].join('|');
      // The same key returns the same account and code after a lost reply.
      if(_createBody!=text){_createBody=text;_createKey=newRequestKey();}
      final result=await api.createStaff(body:body,idempotencyKey:_createKey!);
      if(!current())return;
      _remember(result);
      created=result;_draftRole=null;_createBody=null;
    });
    return created;
  }
  Future<Staff?> update(Staff member,{StaffRole? role,City? city,bool? active,bool reset=false})async{
    Staff? updated;
    await _run((api,current)async{
      final result=await api.updateStaff(id:member.id,ifMatch:'"${member.version}"',body:StaffInput(name:member.name,
        email:member.email??member.username,roleId:role?.id??member.roleId!,cityId:city?.id??member.cityId!,
        active:active,resetAccess:reset?true:null));
      if(!current())return;
      if(result.id!=member.id||result.version<=member.version)throw const FormatException('Invalid staff');
      _remember(result);updated=result;
    });
    return updated;
  }
  // The one-time code is handed to the caller and never kept here.
  void _remember(Staff s){
    final stored=Staff(id:s.id,name:s.name,username:s.username,permissions:s.permissions,active:s.active,version:s.version,
      email:s.email,roleId:s.roleId,cityId:s.cityId);
    _members=List.unmodifiable([..._members.where((m)=>m.id!=s.id),stored]);
  }

  Future<bool> _run(Future<void> Function(NuqlaClient,bool Function()) work)async{
    if(!live||busy)return false;
    final generation=++_generation,session=_session!;
    bool current()=>live&&generation==_generation;
    busy=true;error=null;note=null;notifyListeners();
    try{await work(client(session),current);return current();}
    catch(e){
      if(current())error=e is FormatException&&RegExp('[؀-ۿ]').hasMatch(e.message)?e.message:errorMessage(e);
      return false;
    }finally{if(!_disposed&&generation==_generation){busy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;busy=false;loaded=false;error=null;_roles=const [];_members=const [];_cities=const [];
    _selected=null;_draftRole=null;_draftCity=null;_permissions=const {};_createBody=null;notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
