package com.nuqla.maps

import android.content.Context
import android.graphics.Color
import com.google.android.gms.maps.GoogleMap
import com.google.android.gms.maps.model.MapStyleOptions

/** Gives the Google map the colours of the app that it stands in. The app says
 * with its colour `nuqla_ground` whether it is a dark one. */
internal class GlassMap(context: Context) {
    val ground: Int = context.resources.getIdentifier("nuqla_ground", "color", context.packageName)
        .let { if (it == 0) 0xFFE9EFED.toInt() else context.getColor(it) }
    private val dark = Color.luminance(ground) < .2f
    val route: Int = if (dark) 0xFFFFB84D.toInt() else 0xFF006B69.toInt()
    val words: Int = if (dark) 0xFFB3C6CA.toInt() else 0xFF4A5F6B.toInt()

    fun dress(map: GoogleMap) {
        // A map without the style is still a map.
        if (dark) try { map.setMapStyle(MapStyleOptions(NIGHT)) } catch (_: Exception) {}
    }

    private companion object {
        fun rule(feature: String, element: String, color: String) =
            """{"featureType":"$feature","elementType":"$element","stylers":[{"color":"$color"}]}"""

        // The same colours as the street map that the app draws itself.
        val NIGHT = listOf(
            rule("all", "geometry", "#0E2027"),
            rule("all", "labels.text.fill", "#9FB9BF"),
            rule("all", "labels.text.stroke", "#0E2027"),
            """{"featureType":"poi","elementType":"labels.icon","stylers":[{"visibility":"off"}]}""",
            rule("poi.park", "geometry", "#15352F"),
            rule("road", "geometry", "#274049"),
            rule("road.arterial", "geometry", "#304A53"),
            rule("road.highway", "geometry", "#3A555D"),
            rule("water", "geometry", "#0B3444"),
        ).joinToString(",", "[", "]")
    }
}
