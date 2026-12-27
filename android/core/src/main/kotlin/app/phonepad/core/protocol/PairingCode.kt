package app.phonepad.core.protocol

import java.security.MessageDigest
import java.util.Locale

fun sha256(vararg parts: ByteArray): ByteArray =
    MessageDigest.getInstance("SHA-256").run { parts.forEach(::update); digest() }

fun ByteArray.toHex(): String = joinToString("") { "%02x".format(Locale.ROOT, it.toInt() and 0xff) }

fun String.hexToBytes(): ByteArray {
    if (length % 2 != 0 || any { Character.digit(it, 16) < 0 }) throw ProtocolException("bad hex")
    return ByteArray(length / 2) { substring(it * 2, it * 2 + 2).toInt(16).toByte() }
}

object PairingCode {
    fun commit(np: ByteArray): ByteArray = sha256(np)

    fun compute(certFp: ByteArray, np: ByteArray, nc: ByteArray): String {
        val head = sha256(certFp, np, nc).take(4).fold(0L) { acc, b -> acc shl 8 or (b.toLong() and 0xff) }
        return "%06d".format(Locale.ROOT, head % 1_000_000)
    }
}
