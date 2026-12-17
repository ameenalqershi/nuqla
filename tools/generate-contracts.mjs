import {finalizeScreenContracts} from './finalize-screen-contracts.mjs';
import {expandScreenContracts} from './expand-screen-contracts.mjs';
import fs from 'node:fs';import path from 'node:path';import {fileURLToPath} from 'node:url';
const root=path.resolve(path.dirname(fileURLToPath(import.meta.url)),'..'),schemas={},paths={},ops={};
const primitives={str:{type:'string'},uuid:{type:'string',format:'uuid'},time:{type:'string',format:'date-time'},int:{type:'integer',format:'int32'},long:{type:'integer',format:'int64'},bool:{type:'boolean'},num:{type:'number',format:'double'},url:{type:'string',format:'uri'}};
function schema(t){if(t.endsWith('[]'))return {type:'array',items:schema(t.slice(0,-2))};if(t.startsWith('enum:'))return {type:'string',enum:t.slice(5).split('|')};return primitives[t]?{...primitives[t]}:{$ref:'#/components/schemas/'+t};}
function dto(name,fields){let properties={},required=[];for(const pair of fields.split(' ').filter(Boolean)){let [key,t]=pair.split(':'),optional=key.endsWith('?');key=key.replace(/\?$/,'');if(pair.includes(':enum:'))t='enum:'+pair.split(':enum:')[1];properties[key]=schema(t);if(!optional)required.push(key);}schemas[name]={type:'object',additionalProperties:false,properties,required};}
const defs={
Problem:'type:url title:str status:int detail?:str instance?:str code:str traceId:str',
PageRequest:'cursor?:str limit:int',
Money:'minorUnits:long currency:str',
GeoPoint:'latitude:num longitude:num',
LocationUpdate:'point:GeoPoint recordedAt:time accuracyMeters:num headingDegrees?:num speedMetersPerSecond?:num sequence:long',
Address:'id:uuid label:str formattedAddress:str point:GeoPoint',
PlaceQuery:'query:str near?:GeoPoint',
SavePlace:'label:str kind:enum:home|work|other address:Address',
SavedPlace:'id:uuid kind:enum:home|work|other label:str address:Address version:long',
OtpRequest:'phone:str purpose:enum:signIn|signUp role:enum:rider|captain',
OtpChallenge:'challengeId:uuid expiresAt:time resendAfter:time',
OtpVerify:'challengeId:uuid code:str',
AdminLogin:'username:str password:str otpCode?:str',
RefreshRequest:'refreshToken:str',
Session:'accessToken:str refreshToken:str expiresAt:time actorId:uuid role:enum:rider|captain|control permissions:str[]',
Profile:'id:uuid fullName:str phone:str email?:str emergencyPhone?:str status:enum:active|suspended|pendingDeletion version:long',
UpdateProfile:'fullName:str email?:str emergencyPhone?:str',
Preferences:'language:str pushEnabled:bool marketingEnabled:bool',
Reason:'reasonCode:str notes?:str',
DeletionReceipt:'requestId:uuid status:enum:requested|reviewing|completed requestedAt:time',
Vehicle:'id:uuid captainId:uuid categoryId:uuid make:str model:str plate:str color:str seats:int status:enum:pending|approved|rejected|disabled version:long',
VehicleInput:'categoryId:uuid make:str model:str plate:str color:str seats:int',
VehicleCategory:'id:uuid name:str seats:int enabled:bool version:long',
Document:'id:uuid kind:str status:enum:pending|approved|rejected|expired expiresAt?:time rejectionReason?:str',
UploadTicket:'uploadId:uuid uploadUrl:url expiresAt:time',
DocumentInput:'kind:str uploadId:uuid expiresAt?:time',
Captain:'id:uuid fullName:str phone:str status:enum:pending|approved|rejected|suspended availability:enum:offline|online|break|busy vehicle?:Vehicle rating?:num version:long',
Availability:'state:enum:offline|online|break homeDestination?:GeoPoint breakUntil?:time',
ZoneInput:'name:str polygon:GeoPoint[] enabled:bool',Zone:'id:uuid name:str polygon:GeoPoint[] enabled:bool version:long',
FareRequest:'pickup:Address destination:Address categoryId?:uuid couponCode?:str',
FareQuote:'id:uuid categoryId:uuid categoryName:str seats:int amount:Money distanceMeters:long durationSeconds:int pickupEtaMinSeconds:int pickupEtaMaxSeconds:int available:bool expiresAt:time tariffVersion:long',
PricingRule:'id:uuid zoneId:uuid categoryId:uuid baseFare:Money perKm:Money perMinute:Money minimumFare:Money commissionBasisPoints:int enabled:bool version:long',
DispatchRule:'id:uuid radiusMeters:int offerTimeoutSeconds:int maxAttempts:int version:long',
BookingRequest:'quoteId:uuid paymentMethodId:uuid pickup:Address destination:Address couponCode?:str',
TripParty:'id:uuid displayName:str rating?:num',TripVehicle:'make:str model:str color:str plate:str categoryName:str seats:int',TripStatusEvent:'status:str occurredAt:time',Trip:'id:uuid referenceNumber:str riderId:uuid captainId?:uuid rider:TripParty captain?:TripParty vehicle?:TripVehicle pickupEtaSeconds?:int dropoffEtaSeconds?:int paymentMethod:PaymentMethod timeline:TripStatusEvent[] bookedAt:time completedAt?:time status:enum:searching|assigned|arriving|arrived|inProgress|completed|cancelled|noShow pickup:Address destination:Address quote:FareQuote finalFare?:Money paymentStatus:enum:pending|succeeded|failed|refunded version:long updatedAt:time',
TripAction:'action:enum:arrive|start|complete|cancel|noShow|reassign reasonCode?:str startCode?:str captainId?:uuid',
TripOffer:'id:uuid tripId:uuid pickup:Address destination:Address categoryName:str pickupDistanceMeters:long pickupEtaSeconds:int estimatedEarnings:Money expiresAt:time version:long',
TripRating:'score:int comment?:str',
TripReceipt:'tripId:uuid receiptNumber:str fare:Money waitingFee:Money tip:Money discount:Money paid:Money paymentMethod:PaymentMethod issuedAt:time',
ShareLink:'url:url expiresAt:time',
IncidentInput:'tripId?:uuid category:str description:str location?:GeoPoint',
Incident:'id:uuid tripId?:uuid status:enum:open|investigating|resolved category:str createdAt:time version:long',
Wallet:'id:uuid available:Money held:Money version:long',
LedgerEntry:'id:uuid amount:Money direction:enum:debit|credit kind:str referenceId:uuid occurredAt:time',
TopUpRequest:'amount:Money paymentMethodId:uuid',
TransferRequest:'recipientPhone:str amount:Money',
TransferReceipt:'id:uuid amount:Money status:enum:pending|completed|failed createdAt:time',
PaymentMethod:'id:uuid kind:enum:cash|wallet|provider label:str enabled:bool',
PaymentIntent:'id:uuid reference:str amount:Money status:enum:pending|succeeded|failed|cancelled|refunded checkoutUrl?:url failureCode?:str updatedAt:time version:long',
PaymentRequest:'tripId:uuid paymentMethodId:uuid amount:Money',
TipRequest:'tripId:uuid amount:Money',
RefundRequest:'paymentId:uuid amount:Money reasonCode:str',
Refund:'id:uuid paymentId:uuid amount:Money status:enum:pending|approved|succeeded|failed|rejected version:long',
DailyEarnings:'day:str amount:Money trips:int onlineMinutes:int',Earnings:'gross:Money commission:Money net:Money trips:int onlineMinutes:int netChangeBasisPoints?:int tripsChangeBasisPoints?:int daily:DailyEarnings[] from:time to:time',CaptainPerformance:'rating?:num acceptanceBasisPoints?:int cancellationBasisPoints?:int completionBasisPoints?:int todayTrips:int todayNet:Money acceptanceChangeBasisPoints?:int cancellationChangeBasisPoints?:int daily:Metric[] from:time to:time',ReceivedRating:'id:uuid tripId:uuid score:int comment?:str createdAt:time',
WithdrawalRequest:'amount:Money payoutMethodId:uuid',
Withdrawal:'id:uuid amount:Money status:enum:pending|approved|processing|succeeded|rejected|failed reasonCode?:str version:long',
Settlement:'id:uuid captainId:uuid gross:Money commission:Money net:Money status:enum:pending|approved|paid|failed version:long',
Expense:'id:uuid amount:Money category:str incurredAt:time notes?:str',
PromotionInput:'code:str title:str discountBasisPoints?:int discountAmount?:Money validFrom:time validTo:time enabled:bool',Promotion:'id:uuid code:str title:str discountBasisPoints?:int discountAmount?:Money validFrom:time validTo:time enabled:bool version:long',
CouponCheck:'code:str quoteId?:uuid',
CouponResult:'eligible:bool discount?:Money reasonCode?:str',
Referral:'code:str shareUrl:url',
Incentive:'id:uuid title:str reward:Money progress:int target:int expiresAt:time',
Notice:'id:uuid title:str body:str kind:str readAt?:time createdAt:time',
NoticeInput:'title:str body:str audience:enum:riders|captains|staff|all',
TicketInput:'subject:str category:str message:str tripId?:uuid',
TicketMessage:'id:uuid senderId:uuid body:str createdAt:time',
MessageInput:'body:str',
Ticket:'id:uuid subject:str status:enum:open|inProgress|closed category:str messages:TicketMessage[] version:long',
Staff:'id:uuid name:str username:str permissions:str[] active:bool version:long',
StaffInput:'name:str username:str permissions:str[]',
Approval:'id:uuid actionType:str resourceId:uuid requesterId:uuid status:enum:pending|approved|rejected version:long',
Decision:'decision:enum:approve|reject reasonCode?:str',
Metric:'key:str value:num unit:str',
Dashboard:'metrics:Metric[] generatedAt:time',
ReportRequest:'kind:enum:trips|revenue|captains|riders|payments|audit from:time to:time zoneId?:uuid status?:str',
ReportRow:'id:uuid label:str metrics:Metric[]',
ExportJob:'id:uuid status:enum:queued|running|ready|failed downloadUrl?:url expiresAt?:time',
Setting:'key:str value:str version:long',
SettingInput:'value:str',
AuditEvent:'id:uuid actorId:uuid action:str resourceType:str resourceId?:uuid occurredAt:time correlationId:str',
SystemStatus:'status:enum:healthy|degraded|unavailable checkedAt:time',
ZoneDemand:'zoneId:uuid zoneName:str demand:enum:low|balanced|high availableCaptains:int pendingTrips:int',FleetSnapshot:'available:int busy:int offline:int zones:ZoneDemand[] observedAt:time',FraudReview:'id:uuid reference:str alertType:str paymentId:uuid amount:Money accountReference:str evidenceSummary:str status:enum:pending|approved|rejected version:long',Reconciliation:'id:uuid providerName:str internalReference:str providerReference:str internalAmount:Money providerAmount:Money status:enum:matched|mismatch|pending|approved version:long',PaymentProviderStatus:'id:uuid name:str status:enum:available|degraded|unavailable mode:enum:sandbox|production lastReconciledAt?:time successBasisPoints:int version:long',ContactSession:'contactUri:url expiresAt:time',LiveEvent:'eventId:uuid sequence:long occurredAt:time type:str resourceId:uuid version:long',
TripStartCode:'code:str expiresAt:time',FareOptions:'quotes:FareQuote[]',CaptainLocation:'captainId:uuid location:LocationUpdate availability:enum:offline|online|break|busy',StreamEventHeader:'eventId:uuid streamId:str sequence:long occurredAt:time resourceVersion:long',TripChangedEvent:'header:StreamEventHeader tripId:uuid status:enum:searching|assigned|arriving|arrived|inProgress|completed|cancelled|noShow',OfferChangedEvent:'header:StreamEventHeader offerId:uuid status:enum:available|accepted|rejected|expired|withdrawn expiresAt:time',TripLocationEvent:'header:StreamEventHeader tripId:uuid location:LocationUpdate',PaymentChangedEvent:'header:StreamEventHeader paymentId:uuid status:enum:pending|succeeded|failed|cancelled|refunded',WalletChangedEvent:'header:StreamEventHeader walletId:uuid',NoticeCreatedEvent:'header:StreamEventHeader noticeId:uuid',CaptainAvailabilityEvent:'header:StreamEventHeader captainId:uuid availability:enum:offline|online|break|busy',Health:'status:str'
};
for(const [n,f] of Object.entries(defs))dto(n,f);
const ref=n=>({'$ref':'#/components/schemas/'+n});
function page(t){const n=t+'Page';if(!schemas[n])dto(n,'items:'+t+'[] nextCursor?:str');return n;}
function add(task,role,method,p,id,request,response,opts={}){
const path='/api/v1'+p;const pars=[...p.matchAll(/\{(\w+)\}/g)].map(m=>({name:m[1],in:'path',required:true,schema:{type:'string',format:m[1]==='key'?'':'uuid'}}));for(const a of pars)if(!a.schema.format)delete a.schema.format;
if(opts.page)pars.push({name:'cursor',in:'query',schema:{type:'string'}},{name:'limit',in:'query',schema:{type:'integer',minimum:1,maximum:100,default:25}});
if(opts.filter)pars.push(...opts.filter.map(([name,t])=>({name,in:'query',schema:schema(t)})));
if(opts.idem)pars.push({name:'Idempotency-Key',in:'header',required:true,schema:{type:'string',minLength:16,maxLength:128}});
if(opts.version)pars.push({name:'If-Match',in:'header',required:true,schema:{type:'string',minLength:1,maxLength:128}});
const res={'400':{description:'Validation failed',content:{'application/problem+json':{schema:ref('Problem')}}},'401':{description:'Authentication required'},'403':{description:'Forbidden'},'404':{description:'Resource not found'},'409':{description:'State conflict or idempotency mismatch'},'412':{description:'Version mismatch'},'429':{description:'Rate limited'}};
for(const [code,r] of Object.entries(res))if(!r.content)r.content={'application/problem+json':{schema:ref('Problem')}};
const status=opts.status|| (response?'200':'204');res[status]={description:'Success',...(response?{content:{'application/json':{schema:ref(opts.page?page(response):response)}}}:{})};
const op={operationId:id,tags:[task],summary:id.replace(/([a-z])([A-Z])/g,'$1 $2'), 'x-roles':role.split('|'),'x-work-item':task,'x-implementation-status':id==='health'?'implemented':'planned',...(role.split('|').includes('control')?{'x-control-permission':task.toLowerCase()+'.'+id}:{}),security:role==='anonymous'?[]:[{bearerAuth:[]}],parameters:pars,responses:res};
if(request)op.requestBody={required:true,content:{'application/json':{schema:ref(request)}}};
(paths[path]??={})[method]=op;(ops[task]??=[]).push(id);
}
const O=(t,r,m,p,id,q,s,x)=>add(t,r,m,p,id,q,s,x);
const pg={page:true},idem={idem:true},ver={version:true},iv={idem:true,version:true};
O('ID-01','anonymous','post','/auth/otp','requestOtp','OtpRequest','OtpChallenge');O('ID-01','anonymous','post','/auth/otp/verify','verifyOtp','OtpVerify','Session');O('ID-01','anonymous','post','/auth/admin','adminLogin','AdminLogin','Session');O('ID-01','anonymous','post','/auth/refresh','refreshSession','RefreshRequest','Session');O('ID-01','rider|captain|control','post','/auth/logout','logout',null,null);
O('ID-02','control','get','/staff','listStaff',null,'Staff',pg);O('ID-02','control','post','/staff','createStaff','StaffInput','Staff',idem);O('ID-02','control','put','/staff/{id}','updateStaff','StaffInput','Staff',ver);O('ID-02','control','get','/approvals','listApprovals',null,'Approval',pg);O('ID-02','control','post','/approvals/{id}/decision','decideApproval','Decision','Approval',iv);
O('CUS-01','rider|captain','get','/me','getProfile',null,'Profile');O('CUS-01','rider|captain','put','/me','updateProfile','UpdateProfile','Profile',ver);O('CUS-01','rider|captain','get','/me/preferences','getPreferences',null,'Preferences');O('CUS-01','rider|captain','put','/me/preferences','updatePreferences','Preferences','Preferences');O('CUS-01','rider','post','/me/deletion','requestDeletion','Reason','DeletionReceipt',idem);O('CUS-01','control','get','/riders','listRiders',null,'Profile',pg);O('CUS-01','control','get','/riders/{id}','getRider',null,'Profile');O('CUS-01','control','post','/riders/{id}/suspend','suspendRider','Reason','Profile',iv);
O('CUS-02','rider','get','/me/places','listPlaces',null,'SavedPlace',pg);O('CUS-02','rider','post','/me/places','savePlace','SavePlace','SavedPlace',idem);O('CUS-02','rider','put','/me/places/{id}','updatePlace','SavePlace','SavedPlace',ver);O('CUS-02','rider','delete','/me/places/{id}','deletePlace',null,null,ver);O('CUS-02','rider|captain','post','/locations/search','searchLocations','PlaceQuery','Address',pg);O('CUS-02','rider|captain','post','/locations/reverse','reverseGeocode','GeoPoint','Address');
O('CAP-01','captain','get','/captains/me','getCaptain',null,'Captain');O('CAP-01','captain','post','/captains/me/documents/upload','createDocumentUpload',null,'UploadTicket',idem);O('CAP-01','captain','post','/captains/me/documents','submitDocument','DocumentInput','Document',idem);O('CAP-01','captain','get','/captains/me/documents','listDocuments',null,'Document',pg);O('CAP-01','control','get','/captains','listCaptains',null,'Captain',pg);O('CAP-01','control','get','/captains/{id}','getCaptainById',null,'Captain');O('CAP-01','control','post','/documents/{id}/decision','reviewDocument','Decision','Document',iv);O('CAP-01','control','post','/captains/{id}/decision','reviewCaptain','Decision','Captain',iv);
O('CAP-02','captain','put','/captains/me/vehicle','updateVehicle','VehicleInput','Vehicle',ver);O('CAP-02','captain','put','/captains/me/availability','setAvailability','Availability','Captain',ver);O('CAP-02','control','get','/vehicles','listVehicles',null,'Vehicle',pg);O('CAP-02','control','post','/vehicles/{id}/decision','reviewVehicle','Decision','Vehicle',iv);O('CAP-02','rider|captain|control','get','/vehicle-categories','listCategories',null,'VehicleCategory',pg);O('CAP-02','control','put','/vehicle-categories/{id}','updateCategory','VehicleCategory','VehicleCategory',ver);
O('MAP-01','captain','post','/captains/me/location','updateLocation','LocationUpdate',null);O('MAP-01','rider|captain|control','get','/trips/{id}/location','getTripLocation',null,'LocationUpdate');O('MAP-01','control','get','/zones','listZones',null,'Zone',pg);O('MAP-01','control','post','/zones','createZone','ZoneInput','Zone',idem);O('MAP-01','control','put','/zones/{id}','updateZone','ZoneInput','Zone',ver);
O('PRC-01','rider','post','/fare-quotes','quoteFare','FareRequest','FareQuote',idem);O('PRC-01','control','get','/pricing-rules','listPricing',null,'PricingRule',pg);O('PRC-01','control','put','/pricing-rules/{id}','updatePricing','PricingRule','PricingRule',ver);
O('DSP-01','captain','get','/offers','listOffers',null,'TripOffer',pg);O('DSP-01','captain','post','/offers/{id}/accept','acceptOffer',null,'Trip',iv);O('DSP-01','captain','post','/offers/{id}/reject','rejectOffer','Reason',null,iv);O('DSP-01','control','get','/dispatch-rules','listDispatchRules',null,'DispatchRule',pg);O('DSP-01','control','put','/dispatch-rules/{id}','updateDispatch','DispatchRule','DispatchRule',ver);
O('TRP-01','rider','post','/trips','bookTrip','BookingRequest','Trip',idem);O('TRP-01','rider|captain|control','get','/trips/{id}','getTrip',null,'Trip');O('TRP-01','rider|captain|control','get','/trips','listTrips',null,'Trip',{page:true,filter:[['status','str'],['from','time'],['to','time']]});O('TRP-01','rider|captain|control','post','/trips/{id}/actions','transitionTrip','TripAction','Trip',iv);
O('TRP-02','rider|captain','post','/trips/{id}/rating','rateTrip','TripRating',null,idem);O('TRP-02','rider|captain|control','get','/trips/{id}/receipt','getReceipt',null,'TripReceipt');
O('SAF-01','rider','post','/trips/{id}/share','shareTrip',null,'ShareLink',idem);O('SAF-01','rider','delete','/trips/{id}/share','revokeShare',null,null);O('SAF-01','rider|captain','post','/incidents','createIncident','IncidentInput','Incident',idem);O('SAF-01','control','get','/incidents','listIncidents',null,'Incident',pg);O('SAF-01','control','get','/incidents/{id}','getIncident',null,'Incident');O('SAF-01','control','post','/incidents/{id}/decision','resolveIncident','Decision','Incident',iv);
O('PAY-01','rider|captain','get','/wallet','getWallet',null,'Wallet');O('PAY-01','rider|captain','get','/wallet/entries','listLedgerEntries',null,'LedgerEntry',pg);O('PAY-01','rider','post','/wallet/top-ups','createTopUp','TopUpRequest','PaymentIntent',idem);O('PAY-01','rider','post','/wallet/transfers','transferFunds','TransferRequest','TransferReceipt',idem);
O('PAY-02','rider','get','/payment-methods','listPaymentMethods',null,'PaymentMethod',pg);O('PAY-02','rider','post','/payments','createPayment','PaymentRequest','PaymentIntent',idem);O('PAY-02','rider|control','get','/payments/{id}','getPayment',null,'PaymentIntent');O('PAY-02','rider|control','get','/payments','listPayments',null,'PaymentIntent',pg);O('PAY-02','rider','post','/tips','createTip','TipRequest','PaymentIntent',idem);O('PAY-02','control','post','/refunds','createRefund','RefundRequest','Refund',idem);O('PAY-02','control','get','/refunds','listRefunds',null,'Refund',pg);O('PAY-02','control','post','/refunds/{id}/decision','decideRefund','Decision','Refund',iv);
O('FIN-01','captain','get','/earnings','getEarnings',null,'Earnings',{filter:[['from','time'],['to','time']]});O('FIN-01','captain','post','/withdrawals','requestWithdrawal','WithdrawalRequest','Withdrawal',idem);O('FIN-01','captain|control','get','/withdrawals','listWithdrawals',null,'Withdrawal',pg);O('FIN-01','control','post','/withdrawals/{id}/decision','decideWithdrawal','Decision','Withdrawal',iv);O('FIN-01','captain|control','get','/settlements','listSettlements',null,'Settlement',pg);O('FIN-01','captain|control','get','/settlements/{id}','getSettlement',null,'Settlement');O('FIN-01','control','post','/settlements/{id}/decision','decideSettlement','Decision','Settlement',iv);O('FIN-01','captain','get','/expenses','listExpenses',null,'Expense',pg);O('FIN-01','captain','post','/expenses','addExpense','Expense','Expense',idem);
O('ENG-01','rider|control','get','/promotions','listPromotions',null,'Promotion',pg);O('ENG-01','control','post','/promotions','createPromotion','PromotionInput','Promotion',idem);O('ENG-01','control','put','/promotions/{id}','updatePromotion','PromotionInput','Promotion',ver);O('ENG-01','rider','post','/coupons/check','checkCoupon','CouponCheck','CouponResult');O('ENG-01','rider','get','/referral','getReferral',null,'Referral');O('ENG-01','captain','get','/incentives','listIncentives',null,'Incentive',pg);
O('ENG-02','rider|captain|control','get','/notifications','listNotifications',null,'Notice',pg);O('ENG-02','rider|captain|control','post','/notifications/{id}/read','readNotification',null,null);O('ENG-02','control','post','/notifications','sendNotification','NoticeInput','Notice',idem);O('ENG-02','rider|captain','post','/tickets','createTicket','TicketInput','Ticket',idem);O('ENG-02','rider|captain|control','get','/tickets','listTickets',null,'Ticket',pg);O('ENG-02','rider|captain|control','get','/tickets/{id}','getTicket',null,'Ticket');O('ENG-02','rider|captain|control','post','/tickets/{id}/messages','addTicketMessage','MessageInput','TicketMessage',idem);O('ENG-02','control','post','/tickets/{id}/close','closeTicket','Reason','Ticket',iv);
O('ADM-01','control','get','/dashboard','getDashboard',null,'Dashboard');O('ADM-01','control','post','/reports/query','queryReport','ReportRequest','ReportRow',pg);O('ADM-01','control','post','/reports/exports','createExport','ReportRequest','ExportJob',idem);O('ADM-01','control','get','/reports/exports/{id}','getExport',null,'ExportJob');O('ADM-01','control','get','/events','listEvents',null,'LiveEvent',pg);
O('ADM-02','control','get','/settings','listSettings',null,'Setting',pg);O('ADM-02','control','put','/settings/{key}','updateSetting','SettingInput','Setting',ver);O('ADM-02','control','get','/audit','listAudit',null,'AuditEvent',pg);O('ADM-02','control','get','/system/status','systemStatus',null,'SystemStatus');
O('FIN-01','captain','get','/captains/me/performance','getCaptainPerformance',null,'CaptainPerformance',{filter:[['from','time'],['to','time']]});
O('TRP-01','rider','get','/trips/{id}/start-code','getTripStartCode',null,'TripStartCode');
O('PRC-01','rider','post','/fare-quotes/options','quoteFareOptions','FareRequest','FareOptions');
O('MAP-01','control','get','/captains/locations','listCaptainLocations',null,'CaptainLocation',pg);
O('TRP-02','captain','get','/captains/me/ratings','listReceivedRatings',null,'ReceivedRating',pg);
O('SAF-01','rider|captain','post','/trips/{id}/contact','createTripContact',null,'ContactSession',idem);
O('MAP-01','control','get','/fleet/snapshot','getFleetSnapshot',null,'FleetSnapshot');
O('PAY-02','control','get','/fraud-reviews/{id}','getFraudReview',null,'FraudReview');
O('PAY-02','control','post','/fraud-reviews/{id}/decision','decideFraudReview','Decision','FraudReview',iv);
O('FIN-01','control','get','/reconciliations','listReconciliations',null,'Reconciliation',pg);
O('FIN-01','control','get','/reconciliations/{id}','getReconciliation',null,'Reconciliation');
O('FIN-01','control','post','/reconciliations/{id}/decision','decideReconciliation','Decision','Reconciliation',iv);
O('PAY-02','control','get','/payment-providers','listPaymentProviders',null,'PaymentProviderStatus',pg);
O('PAY-02','control','get','/payment-providers/{id}','getPaymentProvider',null,'PaymentProviderStatus');
O('FND-01','anonymous','get','/health','health',null,'Health');
schemas.StreamEventHeader.properties.streamId.minLength=1;schemas.StreamEventHeader.properties.streamId.maxLength=128;schemas.ReceivedRating.properties.score.minimum=1;schemas.ReceivedRating.properties.score.maximum=5;schemas.Money.properties.currency.pattern='^[A-Z]{3}$';schemas.GeoPoint.properties.latitude.minimum=-90;schemas.GeoPoint.properties.latitude.maximum=90;schemas.GeoPoint.properties.longitude.minimum=-180;schemas.GeoPoint.properties.longitude.maximum=180;schemas.TripRating.properties.score.minimum=1;schemas.TripRating.properties.score.maximum=5;schemas.OtpVerify.properties.code.pattern='^[0-9]{4,8}$';schemas.OtpRequest.properties.phone.pattern='^\\+[1-9][0-9]{7,14}$';schemas.PricingRule.properties.commissionBasisPoints.minimum=0;schemas.PricingRule.properties.commissionBasisPoints.maximum=10000;
schemas.StreamEventHeader.properties.sequence.minimum=1;schemas.StreamEventHeader.properties.resourceVersion.minimum=0;
expandScreenContracts({dto,schemas,paths,ops,add,schema});
finalizeScreenContracts({dto,schemas,paths,ops,add,schema});
const realtime={protocol:'SignalR JSON',hubPath:'/hubs/v1/updates',implementationStatus:'planned',authentication:'JWT; authenticate connection and authorize every subscription against current actor/resource; never trust client-provided group identifiers',recovery:'At least once delivery; deduplicate by eventId, sequence scoped to streamId; gap/reconnect requires authorized REST snapshot before resuming. No guaranteed replay in v1.',methods:[{name:'Subscribe',request:'SubscriptionRequest',response:'SubscriptionReceipt'},{name:'Unsubscribe',request:'UnsubscribeRequest',response:null}],controlEvents:[{name:'subscription.revoked',schema:'SubscriptionRevokedEvent'}],events:[{name:'trip.changed',schema:'TripChangedEvent',snapshotOperationIds:['getTrip'],audience:['rider','captain','control']},{name:'offer.changed',schema:'OfferChangedEvent',snapshotOperationIds:['listOffers'],audience:['captain']},{name:'trip.location',schema:'TripLocationEvent',snapshotOperationIds:['getTripLocation'],audience:['rider','captain','control']},{name:'payment.changed',schema:'PaymentChangedEvent',snapshotOperationIds:['getPayment'],audience:['rider','control']},{name:'wallet.changed',schema:'WalletChangedEvent',snapshotOperationIds:['getWallet'],audience:['rider','captain']},{name:'notice.created',schema:'NoticeCreatedEvent',snapshotOperationIds:['listNotifications'],audience:['rider','captain','control']},{name:'captain.availability',schema:'CaptainAvailabilityEvent',snapshotOperationIds:['listCaptains','getFleetSnapshot'],audience:['control']} ]};
const spec={openapi:'3.0.3',info:{title:'NUQLA API — proposed v1 contract',version:'0.1.0',description:'Contract-first design; only health endpoint is currently implemented. Operations require implementation and acceptance tests. Role scopes, transitions and provider rules are provisional.'},servers:[{url:'https://api.example.invalid'}],'x-realtime':realtime,paths,components:{securitySchemes:{bearerAuth:{type:'http',scheme:'bearer',bearerFormat:'JWT'}},schemas}};
const implemented = new Set(JSON.parse(fs.readFileSync(root+'/docs/contracts/implemented-operations.json')));
for (const op of Object.values(paths).flatMap(Object.values)) op['x-implementation-status'] = implemented.has(op.operationId) ? 'implemented' : 'planned';
spec.components.securitySchemes.bearerAuth.bearerFormat = 'Opaque session token';
spec.info.description = 'Versioned transport specification. See x-implementation-status for tested runtime endpoints; other operations are planned.';
fs.writeFileSync(root+'/docs/contracts/openapi.v1.json',JSON.stringify(spec,null,2)+'\n');
const trace=JSON.parse(fs.readFileSync(root+'/docs/contracts/screen-traceability.json'));for(const row of trace){row.candidateOperationIds=[...new Set(row.workItems.flatMap(i=>ops[i]||[]))];if(row.app==='Captain'&&row.number==='11'){if(!row.workItems.includes('FIN-01'))row.workItems.push('FIN-01');row.candidateOperationIds=['getCaptainPerformance','getEarnings'];} row.integrationStatus='planned';if(!row.candidateOperationIds.length)row.notes='UI-only or cross-cutting state; confirm navigation and dependencies during feature acceptance.';}fs.writeFileSync(root+'/docs/contracts/screen-traceability.json',JSON.stringify(trace,null,2));
const csType=s=>s.$ref?s.$ref.split('/').at(-1):s.type==='array'?'IReadOnlyList<'+csType(s.items)+'>':s.type==='integer'?(s.format==='int64'?'long':'int'):s.type==='number'?'double':s.type==='boolean'?'bool':s.format==='uuid'?'Guid':s.format==='date-time'?'DateTimeOffset':'string';
let cs='// Generated from OpenAPI contract; not domain entities.\n#nullable enable\nusing System.Text.Json.Serialization;\nnamespace Nuqla.Contracts.V1;\n\n';for(const [name,s] of Object.entries(schemas)){let fields=Object.entries(s.properties).sort(([a],[b])=>Number(s.required.includes(b))-Number(s.required.includes(a)));cs+='public sealed record '+name+'(\n'+fields.map(([k,v])=>'    [property: JsonPropertyName("'+k+'"), '+(s.required.includes(k)?'JsonRequired':'JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)')+'] '+csType(v)+(s.required.includes(k)?'':'?')+' '+(k[0].toUpperCase()+k.slice(1)===name?k[0].toUpperCase()+k.slice(1)+'Value':k[0].toUpperCase()+k.slice(1))+(s.required.includes(k)?'':' = null')).join(',\n')+');\n\n';}
const modelDir = root+'/backend/src/Nuqla.Contracts/Models';
fs.mkdirSync(modelDir,{recursive:true});
for (const match of cs.matchAll(/public sealed record (\w+)\([\s\S]*?\);\n/g)) {
  fs.writeFileSync(modelDir+'/'+match[1]+'.cs', '// Generated transport model. Do not hand-edit.\n#nullable enable\nusing System.Text.Json.Serialization;\nnamespace Nuqla.Contracts.V1;\n\n'+match[0]);
}
fs.rmSync(root+'/backend/src/Nuqla.Contracts/V1Contracts.cs',{force:true});
console.log('schemas',Object.keys(schemas).length,'operations',Object.values(paths).reduce((s,p)=>s+Object.keys(p).length,0),'screen maps',trace.length,'without candidate operations',trace.filter(x=>!x.candidateOperationIds.length).length);