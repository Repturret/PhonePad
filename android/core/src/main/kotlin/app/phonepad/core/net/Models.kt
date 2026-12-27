package app.phonepad.core.net

/** [fp] is empty for an address typed by hand. */
data class Host(val name: String, val address: String, val port: Int, val fp: String)

data class Paired(val fp: String, val deviceId: String, val token: String, val name: String, val lastAddress: String)

/** The PC answered with `error{code}`, or the user declined (`rejected`). */
class Refused(val code: String) : java.io.IOException("refused: $code")
