package app.phonepad.core.net

import app.phonepad.core.protocol.*
import java.io.BufferedInputStream
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.net.InetSocketAddress
import java.net.Socket
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager

/** Silence after which an established connection counts as lost; the PC uses the same figure. */
private const val IDLE_MS = 8000

/** What [PadClient] needs from a connection. No call here may be made on an Android UI thread. */
interface Link {
    val fingerprint: String
    fun read(): Msg
    fun write(message: Msg)
    fun close()
}

/** One TLS connection. The server is identified by the SHA-256 of its certificate, not by a CA. */
internal class Connection private constructor(
    private val socket: SSLSocket,
    override val fingerprint: String,
) : Link {
    private val input = BufferedInputStream(socket.inputStream)
    private val output = socket.outputStream

    /** Next message; throws when the connection ends or stays silent too long. */
    override fun read(): Msg {
        val line = ByteArrayOutputStream()
        while (true) {
            val b = input.read()
            if (b < 0) throw IOException("connection closed")
            if (b == '\n'.code) break
            if (line.size() >= Protocol.MAX_LINE_BYTES) throw ProtocolException("line too long")
            line.write(b)
        }
        return Codec.decode(line.toString("UTF-8"))
    }

    @Synchronized
    override fun write(message: Msg) {
        output.write((Codec.encode(message) + "\n").toByteArray())
        output.flush()
    }

    override fun close() {
        // Closing the TCP socket underneath unblocks a reader on every platform.
        try {
            socket.close()
        } catch (_: IOException) {
        }
    }

    companion object {
        fun open(address: String, port: Int, expectedFp: String?, timeoutMs: Int): Connection {
            var seen = ""
            val trust = object : X509TrustManager {
                override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) {
                    seen = sha256(chain[0].encoded).toHex()
                    if (!expectedFp.isNullOrEmpty() && seen != expectedFp) {
                        throw CertificateException("this is not the paired PC")
                    }
                }
                override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) =
                    throw CertificateException("not a server")
                override fun getAcceptedIssuers() = emptyArray<X509Certificate>()
            }
            val context = SSLContext.getInstance("TLS").apply { init(null, arrayOf(trust), null) }
            val plain = Socket()
            try {
                plain.connect(InetSocketAddress(address, port), timeoutMs)
                plain.tcpNoDelay = true
                plain.soTimeout = timeoutMs
                val socket = context.socketFactory.createSocket(plain, address, port, true) as SSLSocket
                socket.startHandshake()
                plain.soTimeout = IDLE_MS
                return Connection(socket, seen)
            } catch (e: IOException) {
                plain.close()
                throw e
            }
        }
    }
}
