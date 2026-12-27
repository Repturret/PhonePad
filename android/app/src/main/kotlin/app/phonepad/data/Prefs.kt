package app.phonepad.data

import android.content.Context
import app.phonepad.core.gesture.GestureConfig
import app.phonepad.core.net.Paired
import java.util.UUID

/** Settings and the one paired PC. Kept in private storage; backup is off in the manifest. */
class Prefs(context: Context) {
    private val store = context.getSharedPreferences("phonepad", Context.MODE_PRIVATE)

    val deviceId: String
        get() = store.getString("deviceId", null)
            ?: UUID.randomUUID().toString().also { store.edit().putString("deviceId", it).apply() }

    /** Chosen on the PC, kept so it applies before the next connection. */
    var orientation: String
        get() = store.getString("orientation", "auto")!!
        set(value) {
            store.edit().putString("orientation", value).apply()
        }

    var paired: Paired?
        get() {
            val fp = store.getString("fp", null) ?: return null
            return Paired(
                fp,
                deviceId,
                store.getString("token", "")!!,
                store.getString("name", "")!!,
                store.getString("address", "")!!,
            )
        }
        set(value) {
            val edit = store.edit()
            if (value == null) {
                listOf("fp", "token", "name", "address").forEach(edit::remove)
            } else {
                edit.putString("fp", value.fp).putString("token", value.token)
                    .putString("name", value.name).putString("address", value.lastAddress)
            }
            edit.apply()
        }

    /** Recent connection events, newest first. */
    var history: List<String>
        get() = store.getString("history", "")!!.lines().filter { it.isNotEmpty() }
        set(value) {
            store.edit().putString("history", value.take(20).joinToString("\n")).apply()
        }

    var gestures: GestureConfig
        get() = GestureConfig(store.getBoolean("tapToClick", true))
        set(value) {
            store.edit().putBoolean("tapToClick", value.tapToClick).apply()
        }
}
