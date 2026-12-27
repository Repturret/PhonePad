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

    var gestures: GestureConfig
        get() = GestureConfig(store.getBoolean("tapToClick", true), store.getFloat("sensitivity", 1f))
        set(value) {
            store.edit().putBoolean("tapToClick", value.tapToClick).putFloat("sensitivity", value.sensitivity).apply()
        }
}
