import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// Only the already-authorized map presentation crosses the native bridge.
/// The actual route geometry is not inferred from two endpoints.
final class TripMapFrame {
  TripMapFrame({required this.tripId,required this.version,required List<GeoPoint> points,
    required this.captain,required this.target,required this.expiresAt,
    required this.top,required this.bottom}):points=List.unmodifiable(points) {
    if(version<1||this.points.length<2||this.points.length>10000||
        [...this.points,captain,target].any((p)=>!validPoint(p))||
        this.points.every((p)=>p.latitude==this.points.first.latitude&&p.longitude==this.points.first.longitude)||
        top<0||top>200||bottom<0||bottom>200)throw const FormatException('Invalid map frame');
  }
  final String tripId;
  final int version,top,bottom;
  final List<GeoPoint> points;
  final GeoPoint captain,target;
  final DateTime expiresAt;
  static bool validPoint(GeoPoint p)=>p.latitude.isFinite&&p.longitude.isFinite&&
      p.latitude.abs()<=90&&p.longitude.abs()<=180;
  bool get fresh {
    final remaining=expiresAt.difference(DateTime.now().toUtc());
    return remaining>Duration.zero&&remaining<=const Duration(seconds:30);
  }
  static List<double> _pair(GeoPoint p)=>[p.latitude,p.longitude];
  Map<String,dynamic> toNative()=>{
    'points':points.map(_pair).toList(growable:false),'captain':_pair(captain),
    'target':_pair(target),'top':top,'bottom':bottom,'expiresAt':expiresAt.millisecondsSinceEpoch,
  };
}

Widget unavailableTripMap(String message)=>ColoredBox(color:const Color(0xFFE8EDF0),
  child:Center(child:Text(message,textDirection:TextDirection.rtl,
    style:const TextStyle(fontFamily:'Tajawal',fontSize:15,color:Color(0xFF607586)))));

/// Reuse the platform view while the same current trip's route updates.
/// Native independently expires every frame, including when Dart stalls.
final class GoogleTripMap extends StatefulWidget {
  const GoogleTripMap({super.key,required this.frame});
  final TripMapFrame frame;
  @override
  State<GoogleTripMap> createState()=>_GoogleTripMapState();
}
final class _GoogleTripMapState extends State<GoogleTripMap> {
  MethodChannel? _channel;
  bool _failed=false;
  int _revision=0;
  @override
  void didUpdateWidget(covariant GoogleTripMap oldWidget){
    super.didUpdateWidget(oldWidget);
    if(!identical(oldWidget.frame,widget.frame))unawaited(_send());
  }
  Future<void> _send()async{
    final channel=_channel;
    if(channel==null)return;
    final generation=++_revision;
    final frame=widget.frame;
    try{
      if(!frame.fresh){
        await channel.invokeMethod<void>('clear');
        return;
      }
      final ok=await channel.invokeMethod<bool>('update',frame.toNative());
      if(mounted&&generation==_revision&&ok!=true)setState(()=>_failed=true);
    }catch(_){
      if(mounted&&generation==_revision)setState(()=>_failed=true);
    }
  }
  @override
  Widget build(BuildContext context){
    if(!widget.frame.fresh||_failed||kIsWeb||defaultTargetPlatform!=TargetPlatform.android)
      return unavailableTripMap('الموقع أو المسار غير متاح');
    return AndroidView(viewType:'nuqla/trip-map',
      key:ValueKey(widget.frame.tripId),
      creationParams:widget.frame.toNative(),creationParamsCodec:const StandardMessageCodec(),
      gestureRecognizers:{Factory<OneSequenceGestureRecognizer>(()=>EagerGestureRecognizer())},
      onPlatformViewCreated:(id){
        if(!mounted)return;
        _channel=MethodChannel('nuqla/trip-map/$id');
        unawaited(_send());
      });
  }
  @override
  void dispose(){
    ++_revision;
    final channel=_channel;_channel=null;
    if(channel!=null)unawaited(channel.invokeMethod<void>('clear').catchError((Object _){}));
    super.dispose();
  }
}
