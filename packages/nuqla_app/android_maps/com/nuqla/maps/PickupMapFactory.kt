package com.nuqla.maps

import android.content.Context
import android.content.pm.PackageManager
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.View
import android.widget.FrameLayout
import android.widget.TextView
import androidx.lifecycle.DefaultLifecycleObserver
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleOwner
import com.google.android.gms.common.ConnectionResult
import com.google.android.gms.common.GoogleApiAvailability
import com.google.android.gms.maps.CameraUpdateFactory
import com.google.android.gms.maps.GoogleMap
import com.google.android.gms.maps.MapView
import com.google.android.gms.maps.model.BitmapDescriptorFactory
import com.google.android.gms.maps.model.LatLng
import com.google.android.gms.maps.model.Marker
import com.google.android.gms.maps.model.MarkerOptions
import io.flutter.embedding.android.FlutterActivity
import io.flutter.plugin.common.BinaryMessenger
import io.flutter.plugin.common.MethodChannel
import io.flutter.plugin.common.StandardMessageCodec
import io.flutter.plugin.platform.PlatformView
import io.flutter.plugin.platform.PlatformViewFactory

/** User-controlled pickup pin, separate from the GPS acquisition path.
 * Only genuine gesture completion sends coordinates back for geocoding.
 * Initial camera positioning is never implicit selection. */
class PickupMapFactory(private val activity: FlutterActivity, private val messenger: BinaryMessenger)
    : PlatformViewFactory(StandardMessageCodec.INSTANCE) {
    override fun create(context: Context, viewId: Int, args: Any?): PlatformView =
        PickupMapView(activity,messenger,viewId,args)
}

private class PickupMapView(private val activity: FlutterActivity, messenger: BinaryMessenger,
    viewId: Int, args: Any?) : PlatformView, DefaultLifecycleObserver {
    private val look = GlassMap(activity)
    private val root = FrameLayout(activity).apply { setBackgroundColor(look.ground) }
    private val channel = MethodChannel(messenger,"nuqla/pickup-map/$viewId")
    private val handler = Handler(Looper.getMainLooper())
    private var native: MapView? = null
    private var map: GoogleMap? = null
    private var marker: Marker? = null
    private var disposed = false
    private var started = false
    private var resumed = false
    private var moving = false
    private var confirmedPoint: LatLng? = null
    private val loadTimeout = Runnable { closeMap("تعذر تحميل خريطة Google") }

    private fun coordinate(value: Any?): LatLng? {
        val pair=value as? List<*> ?: return null
        if(pair.size!=2)return null
        val lat=(pair[0] as? Number)?.toDouble() ?: return null
        val lon=(pair[1] as? Number)?.toDouble() ?: return null
        if(!lat.isFinite()||!lon.isFinite()||lat !in -90.0..90.0||lon !in -180.0..180.0)return null
        return LatLng(lat,lon)
    }
    private fun configured(): Boolean=try {
        val key=activity.packageManager.getApplicationInfo(activity.packageName,
            PackageManager.GET_META_DATA).metaData?.getString("com.google.android.geo.API_KEY")
        !key.isNullOrBlank()&&GoogleApiAvailability.getInstance().isGooglePlayServicesAvailable(activity)==ConnectionResult.SUCCESS
    }catch(_:Exception){false}

    init {
        channel.setMethodCallHandler { call, reply ->
            if(disposed){reply.success(false);return@setMethodCallHandler}
            when(call.method){
                "candidate" -> {
                    val point=coordinate(call.arguments)
                    // An asynchronous geocode must not move the pin while
                    // a new gesture is active.
                    if(!moving){confirmedPoint=point;showMarker(point)}
                    reply.success(true)
                }
                else -> reply.notImplemented()
            }
        }
        val input=args as? Map<*,*>
        val anchor=coordinate(input?.get("anchor"))
        confirmedPoint=coordinate(input?.get("candidate"))
        if(!configured())message("خريطة Google غير مهيأة")
        else if(anchor==null||!activity.lifecycle.currentState.isAtLeast(Lifecycle.State.RESUMED))
            message("نقطة بدء الخريطة غير متاحة")
        else try {
            val view=MapView(activity)
            native=view;root.addView(view,FrameLayout.LayoutParams(-1,-1))
            view.onCreate(null)
            activity.lifecycle.addObserver(this)
            handler.postDelayed(loadTimeout,15000L)
            view.getMapAsync { google ->
                if(disposed||native!==view)return@getMapAsync
                map=google
                look.dress(google)
                val density=activity.resources.displayMetrics.density
                google.setPadding(0,(190*density).toInt(),0,(150*density).toInt())
                google.uiSettings.isMapToolbarEnabled=false
                google.uiSettings.isMyLocationButtonEnabled=false
                google.uiSettings.isCompassEnabled=false
                google.uiSettings.isZoomControlsEnabled=false
                google.setOnMapLoadedCallback { if(native===view)handler.removeCallbacks(loadTimeout) }
                google.moveCamera(CameraUpdateFactory.newLatLngZoom(anchor,16f))
                showMarker(confirmedPoint)
                google.setOnCameraMoveStartedListener { reason ->
                    if(reason==GoogleMap.OnCameraMoveStartedListener.REASON_GESTURE&&!moving&&resumed){
                        moving=true
                        confirmedPoint=null
                        showMarker(google.cameraPosition.target)
                        channel.invokeMethod("moving",null)
                    }
                }
                google.setOnCameraMoveListener { if(moving)marker?.position=google.cameraPosition.target }
                google.setOnCameraIdleListener {
                    if(moving&&resumed){
                        moving=false
                        val point=google.cameraPosition.target
                        showMarker(point)
                        channel.invokeMethod("selected",listOf(point.latitude,point.longitude))
                    }
                }
                google.setOnMapClickListener { point ->
                    if(resumed&&!moving){
                        confirmedPoint=null
                        channel.invokeMethod("moving",null)
                        showMarker(point)
                        channel.invokeMethod("selected",listOf(point.latitude,point.longitude))
                    }
                }
            }
        }catch(_:Exception){closeMap("تعذر تحميل خريطة Google")}
    }
    private fun showMarker(point: LatLng?){
        marker?.remove();marker=null
        if(point!=null)marker=map?.addMarker(MarkerOptions().position(point)
            .icon(BitmapDescriptorFactory.defaultMarker(BitmapDescriptorFactory.HUE_GREEN))
            .title("نقطة الانطلاق"))
    }
    private fun message(text: String){
        root.removeAllViews()
        root.addView(TextView(activity).apply {
            this.text=text;textSize=14f;setTextColor(look.words)
            gravity=Gravity.CENTER;textDirection=View.TEXT_DIRECTION_RTL
        },FrameLayout.LayoutParams(-1,-1))
    }
    override fun onStart(owner: LifecycleOwner){if(!started){native?.onStart();started=true}}
    override fun onResume(owner: LifecycleOwner){if(!resumed){native?.onResume();resumed=true}}
    override fun onPause(owner: LifecycleOwner){closeMap("أعد تحديد نقطة الانطلاق")}
    override fun onStop(owner: LifecycleOwner){if(started){native?.onStop();started=false}}
    override fun onDestroy(owner: LifecycleOwner){dispose()}
    private fun closeMap(text: String){
        handler.removeCallbacks(loadTimeout);activity.lifecycle.removeObserver(this)
        moving=false;confirmedPoint=null;marker=null
        try { map?.clear() }catch(_:Exception){}
        map=null
        val view=native;native=null
        if(resumed)try {view?.onPause()}catch(_:Exception){}
        if(started)try {view?.onStop()}catch(_:Exception){}
        started=false;resumed=false
        try {view?.onDestroy()}catch(_:Exception){}
        message(text)
    }
    override fun getView(): View=root
    override fun dispose(){
        if(disposed)return
        disposed=true;channel.setMethodCallHandler(null)
        closeMap("");root.removeAllViews()
    }
}
