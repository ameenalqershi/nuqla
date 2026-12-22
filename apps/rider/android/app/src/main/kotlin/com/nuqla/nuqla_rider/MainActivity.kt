package com.nuqla.nuqla_rider

import android.Manifest
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.location.Location
import android.location.LocationListener
import android.location.LocationManager
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.provider.Settings
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

/** Foreground GPS only. No last-known, mock, network-derived, or invented fix. */
class MainActivity : FlutterActivity() {
    private val handler = Handler(Looper.getMainLooper())
    private val manager by lazy { getSystemService(Context.LOCATION_SERVICE) as LocationManager }
    private var permissionResult: MethodChannel.Result? = null
    private var fixResult: MethodChannel.Result? = null
    private var listener: LocationListener? = null
    private var resumed = false
    private val timeout = Runnable { failFix("gps_timeout", "No fresh GPS observation") }

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        flutterEngine.platformViewsController.registry.registerViewFactory(
            "nuqla/trip-map", com.nuqla.maps.TripMapFactory(this, flutterEngine.dartExecutor.binaryMessenger))
        flutterEngine.platformViewsController.registry.registerViewFactory(
            "nuqla/pickup-map", com.nuqla.maps.PickupMapFactory(this, flutterEngine.dartExecutor.binaryMessenger))
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "nuqla/rider/location")
            .setMethodCallHandler { call, result ->
                when (call.method) {
                    "authorize" -> authorize(result)
                    "read" -> read(result)
                    "openSettings" -> openSettings(result)
                    "cancel" -> {
                        failFix("cancelled", "Observation cancelled")
                        result.success(null)
                    }
                    else -> result.notImplemented()
                }
            }
    }

    /** Refused permission is changed on the app's own page, a switched off GPS on the phone's location page. */
    private fun openSettings(result: MethodChannel.Result) {
        val page = if (finePermission()) Intent(Settings.ACTION_LOCATION_SOURCE_SETTINGS)
            else Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", packageName, null))
        try {
            startActivity(page)
            result.success(true)
        } catch (_: ActivityNotFoundException) {
            result.success(false)
        }
    }

    private fun finePermission(): Boolean =
        checkSelfPermission(Manifest.permission.ACCESS_FINE_LOCATION) == PackageManager.PERMISSION_GRANTED

    private fun authorize(result: MethodChannel.Result) {
        if (!resumed || permissionResult != null) {
            result.success(false)
            return
        }
        if (finePermission()) {
            result.success(true)
            return
        }
        permissionResult = result
        requestPermissions(arrayOf(Manifest.permission.ACCESS_FINE_LOCATION,
            Manifest.permission.ACCESS_COARSE_LOCATION), 7301)
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (requestCode == 7301) {
            permissionResult?.success(finePermission())
            permissionResult = null
        }
    }

    @Suppress("MissingPermission", "DEPRECATION")
    private fun read(result: MethodChannel.Result) {
        if (!finePermission()) {
            result.error("permission_denied", "Precise location permission required", null)
            return
        }
        if (!resumed || !manager.isProviderEnabled(LocationManager.GPS_PROVIDER)) {
            result.error("gps_unavailable", "Foreground precise GPS is required", null)
            return
        }
        if (fixResult != null) {
            result.error("busy", "GPS request already active", null)
            return
        }
        fixResult = result
        val callback = object : LocationListener {
            override fun onLocationChanged(location: Location) {
                val ageNanos = SystemClock.elapsedRealtimeNanos() - location.elapsedRealtimeNanos
                if (!resumed || !finePermission() || location.isFromMockProvider ||
                    location.provider != LocationManager.GPS_PROVIDER || !location.hasAccuracy() ||
                    ageNanos < 0 || ageNanos > 3_000_000_000L) return
                val response = mutableMapOf<String, Any>(
                    "latitude" to location.latitude, "longitude" to location.longitude,
                    "accuracy" to location.accuracy.toDouble(), "timeMillis" to location.time
                )
                if (location.hasBearing()) response["bearing"] = location.bearing.toDouble()
                if (location.hasSpeed()) response["speed"] = location.speed.toDouble()
                val pending = fixResult
                clearFix()
                pending?.success(response)
            }
            override fun onProviderDisabled(provider: String) {
                failFix("gps_unavailable", "GPS disabled")
            }
            override fun onProviderEnabled(provider: String) {}
            override fun onStatusChanged(provider: String?, status: Int, extras: Bundle?) {}
        }
        listener = callback
        try {
            manager.requestLocationUpdates(LocationManager.GPS_PROVIDER, 0L, 0f, callback, Looper.getMainLooper())
            handler.postDelayed(timeout, 8000L)
        } catch (_: Exception) {
            failFix("gps_unavailable", "GPS observation unavailable")
        }
    }

    private fun clearFix() {
        handler.removeCallbacks(timeout)
        listener?.let { try { manager.removeUpdates(it) } catch (_: SecurityException) { } }
        listener = null
        fixResult = null
    }
    private fun failFix(code: String, message: String) {
        val pending = fixResult
        clearFix()
        pending?.error(code, message, null)
    }
    override fun onResume() {
        super.onResume()
        resumed = true
    }
    override fun onPause() {
        resumed = false
        failFix("cancelled", "App is not in foreground")
        super.onPause()
    }
    override fun onDestroy() {
        failFix("cancelled", "Activity destroyed")
        permissionResult?.success(false)
        permissionResult = null
        super.onDestroy()
    }
}
