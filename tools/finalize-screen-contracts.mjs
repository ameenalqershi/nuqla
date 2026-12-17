// Final contract-only additions for screen journeys; no runtime endpoint implementation.
export function finalizeScreenContracts({dto,schemas,paths,ops,add,schema}) {
 const op=id=>{const x=Object.values(paths).flatMap(Object.values).find(o=>o.operationId===id);if(!x)throw Error(id);return x;};
 const set=(n,k,t,required=true)=>{const s=schemas[n];s.properties[k]=schema(t);s.required=s.required.filter(x=>x!==k);if(required)s.required.push(k);};
 const request=(id,n)=>op(id).requestBody={required:true,content:{'application/json':{schema:schema(n)}}};
 const response=(id,n)=>{const o=op(id);for(const k of Object.keys(o.responses))if(k.startsWith('2'))delete o.responses[k];o.responses['200']={description:'Success',content:{'application/json':{schema:schema(n)}}};};
 const rules=(id,r)=>op(id)['x-domain-invariants']=[...(op(id)['x-domain-invariants']||[]),...r];
 const A=(...args)=>add(...args),iv={idem:true,version:true},idem={idem:true};
 dto('FieldError','field:str code:str message?:str');
 set('Problem','fieldErrors','FieldError[]',false);
 set('Problem','retryAfterSeconds','int',false);schemas.Problem.properties.retryAfterSeconds.minimum=0;
 dto('RouteGeometry','points:GeoPoint[] distanceMeters:long durationSeconds:int calculatedAt:time');
 set('FareOptions','route','RouteGeometry',false);
 dto('TripRoute','tripId:uuid route:RouteGeometry remainingDistanceMeters:long remainingSeconds:int version:long');
 A('MAP-01','rider|captain|control','get','/trips/{id}/route','getTripRoute',null,'TripRoute');
 dto('UploadHeader','name:str value:str');
 set('UploadTicket','requiredHeaders','UploadHeader[]');
 dto('UploadState','uploadId:uuid status:enum:pending|verifying|ready|rejected|expired attachmentId?:uuid failureCode?:str');
 A('ENG-02','rider|captain|control','post','/attachments/uploads/{id}/complete','completeAttachmentUpload',null,'UploadState',idem);
 A('ENG-02','rider|captain|control','get','/attachments/uploads/{id}','getAttachmentUploadState',null,'UploadState');
 A('CAP-01','captain','post','/captains/me/documents/uploads/{id}/complete','completeDocumentUpload',null,'UploadState',idem);
 A('CAP-01','captain','get','/captains/me/documents/uploads/{id}','getDocumentUploadState',null,'UploadState');
 for(const id of ['completeAttachmentUpload','completeDocumentUpload'])rules(id,['Upload owner only; verify actual size, MIME, digest and scan before ready. Never accept caller assertion as proof.']);
 for(const id of ['createAttachmentUpload','createDocumentUpload'])rules(id,['Upload raw bytes by signed PUT, using exact requiredHeaders and contentType, before expiry; do not send app bearer token to storage host. Finalize then poll until ready.']);
 dto('SharedTripSnapshot','status:enum:assigned|arriving|arrived|inProgress|completed|cancelled|noShow location?:GeoPoint destination?:GeoPoint etaSeconds?:int updatedAt:time expiresAt:time');
 A('SAF-01','anonymous','get','/shared-trip','resolveSharedTrip',null,'SharedTripSnapshot',{filter:[['token','str']]});
 const token=op('resolveSharedTrip').parameters.find(x=>x.name==='token');token.required=true;token.schema.minLength=32;token.schema.maxLength=256;
 rules('resolveSharedTrip',['Opaque high-entropy revocable token; no rider/captain identity, phone, payment data or trip ID; no data after revocation/expiry; no-store response.']);
 dto('ApprovalConfirmation','decision:enum:approve|reject commandDigest:str reasonCode?:str notes?:str');
 set('Approval','commandDigest','str');set('Approval','expiresAt','time');set('Approval','resourceVersion','long');
 schemas.Approval.properties.commandDigest.pattern='^[0-9a-f]{64}$';
 schemas.ApprovalConfirmation.properties.commandDigest.pattern='^[0-9a-f]{64}$';
 // Approval requests capture a typed, immutable command; no business mutation on preview.
 A('ID-02','control','get','/approvals/{id}','getApproval',null,'Approval');
 A('FIN-01','control','post','/settlements/{id}/approval-requests','requestSettlementApproval','SettlementDecision','Approval',iv);
 A('PAY-02','control','post','/refunds/approval-requests','requestRefundApproval','RefundRequest','Approval',idem);
 A('ID-02','control','post','/captains/{id}/approval-requests','requestCaptainAccountApproval','AccountAction','Approval',iv);
 A('ID-02','control','post','/riders/{id}/approval-requests','requestRiderAccountApproval','AccountAction','Approval',iv);
 A('FIN-01','control','post','/reconciliations/{id}/approval-requests','requestReconciliationApproval','Decision','Approval',iv);
 request('decideApproval','ApprovalConfirmation');
 for(const id of ['requestSettlementApproval','requestRefundApproval','requestCaptainAccountApproval','requestRiderAccountApproval','requestReconciliationApproval'])rules(id,['Create approval proposal only, bind exact command digest/resource version/requester, never apply the business mutation.']);
 rules('decideApproval',['Require matching digest, current resource version, distinct authorized approver, unexpired proposal; execute only the exact approved command once; audit decision.']);
 for(const id of ['decideSettlement','createRefund','changeCaptainAccount','changeRiderAccount','decideReconciliation'])rules(id,['Direct mutation must reject approval-required operations without an approved immutable proposal. Approval execution is server-side only.']);
 set('NoticePreview','id','uuid');set('NoticePreview','expiresAt','time');
 dto('NoticeConfirmation','previewId:uuid');request('sendNotification','NoticeConfirmation');
 rules('sendNotification',['Confirm exact immutable preview and audience; reject expired preview or changed scope; one publication per idempotency key.']);
 dto('RatingReceipt','tripId:uuid score:int tipPayment?:PaymentIntent');
 schemas.RatingReceipt.properties.score.minimum=1;schemas.RatingReceipt.properties.score.maximum=5;
 response('rateTrip','RatingReceipt');
 rules('rateTrip',['Only completed trip participants; one rating per actor; rider tip optional and captured once from server-verified fare; captain cannot tip; return payment intent if tip requested.']);
 rules('createTip',['Reject a duplicate tip already requested by rateTrip or another tip operation.']);
 dto('SubscriptionRequest','kind:enum:trip|offers|wallet|notifications|fleet|payment resourceId?:uuid');
 dto('SubscriptionReceipt','streamId:str sequence:long resourceVersion:long');
 dto('UnsubscribeRequest','streamId:str');
 dto('SubscriptionRevokedEvent','header:StreamEventHeader reasonCode:str');
 // Machine-readable failure semantics for business screens. Common statuses are shared, with per-operation additions.
 const fail=(id,status,codes)=>{const o=op(id);o.responses[String(status)]??={description:'Request rejected',content:{'application/problem+json':{schema:schema('Problem')}}};o.responses[String(status)]['x-error-codes']=codes;};
 for(const o of Object.values(paths).flatMap(Object.values)){
   if(o.operationId==='health')continue;
   for(const [status,codes] of Object.entries({400:['validation_failed'],401:['authentication_required','invalid_or_expired_token'],403:['forbidden','resource_scope_denied'],404:['not_found'],409:['state_conflict','idempotency_conflict'],412:['version_conflict'],429:['rate_limited']}))if(o.responses[status])o.responses[status]['x-error-codes']=codes;
 }
 for(const id of ['verifyOtp','confirmPhoneChange','requestDeletion'])fail(id,400,['validation_failed','verification_invalid','verification_expired']);
 fail('adminLogin',401,['invalid_credentials','mfa_required','mfa_invalid']);
 fail('bookTrip',409,['quote_expired','quote_unavailable','active_trip_exists','idempotency_conflict','coupon_unavailable']);
 fail('acceptOffer',409,['offer_expired','offer_already_taken','captain_unavailable','idempotency_conflict']);
 fail('transitionTrip',409,['invalid_trip_transition','start_code_invalid','start_code_expired','cancellation_quote_expired','state_conflict']);
 for(const id of ['transferFunds','createTopUp','createPayment','requestWithdrawal','createTip'])fail(id,409,['insufficient_balance','quote_expired','payment_pending','idempotency_conflict','state_conflict']);
 fail('decideApproval',409,['approval_expired','approval_already_decided','command_digest_mismatch','state_conflict']);
 fail('decideApproval',403,['forbidden','self_approval_forbidden','resource_scope_denied']);
 fail('sendNotification',409,['preview_expired','audience_changed','idempotency_conflict']);
 for(const id of ['createAttachmentUpload','createDocumentUpload','completeAttachmentUpload','completeDocumentUpload']){fail(id,413,['file_too_large']);fail(id,415,['unsupported_media_type']);}
 fail('resolveSharedTrip',410,['share_expired_or_revoked']);
 // Temporary dependency outages already emitted by the implemented/prepared
 // handlers. Never turn a source outage into a successful empty response.
 // Keep these operation-specific: no blanket 503 for unrelated operations.
 const temporaryUnavailable = (ids,codes) => {
   for(const id of ids) {
     fail(id,503,codes);
     op(id).responses['503'].description='Required service temporarily unavailable';
   }
 };
 temporaryUnavailable(['getDashboard','listEvents','getReportSummary','getDemandForecast','getAnalyticsSummary',
   'getTripReport','getRevenueReport','getCaptainReport','getRiderReport','getPaymentReport'],['report_source_unavailable']);
 temporaryUnavailable(['createExport'],['report_format_unavailable']);
 temporaryUnavailable(['quoteFare','quoteFareOptions'],['maps_unavailable','storage_unavailable']);
 temporaryUnavailable(['createAttachmentUpload','getAttachmentAccess','listPromotions','checkCoupon','getReferral'],['storage_unavailable']);
 temporaryUnavailable(['searchLocations','reverseGeocode','getTripRoute','getMapContext'],['maps_unavailable']);

}
