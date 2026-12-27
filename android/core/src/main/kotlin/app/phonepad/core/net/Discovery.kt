package app.phonepad.core.net

import app.phonepad.core.protocol.Codec
import app.phonepad.core.protocol.Msg
import app.phonepad.core.protocol.Protocol
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.withContext
import java.io.IOException
import java.net.*

/** Broadcasts on every interface, which covers Wi-Fi and USB tethering alike. */
suspend fun discover(timeoutMs: Long = 1000): List<Host> = withContext(Dispatchers.IO) {
    val found = LinkedHashMap<String, Host>()
    try {
        DatagramSocket().use { socket ->
            socket.broadcast = true
            socket.soTimeout = 100
            val request = Codec.encode(Msg.Discover(Protocol.VERSION)).toByteArray()
            for (target in broadcastAddresses()) {
                try {
                    socket.send(DatagramPacket(request, request.size, target, Protocol.UDP_PORT))
                } catch (_: IOException) {
                    // One unreachable interface must not hide PCs on the others.
                }
            }
            val end = System.nanoTime() + timeoutMs * 1_000_000
            val buffer = ByteArray(Protocol.MAX_LINE_BYTES)
            while (System.nanoTime() < end) {
                ensureActive()
                val packet = DatagramPacket(buffer, buffer.size)
                try {
                    socket.receive(packet)
                    val here = Codec.decode(String(packet.data, 0, packet.length)) as? Msg.Here ?: continue
                    val address = packet.address.hostAddress ?: continue
                    found["${here.fp}@$address"] = Host(here.name, address, here.port, here.fp)
                } catch (_: SocketTimeoutException) {
                } catch (_: IOException) {
                }
            }
        }
    } catch (_: SocketException) {
    }
    found.values.toList()
}

private fun broadcastAddresses(): Set<InetAddress> {
    val interfaces = NetworkInterface.getNetworkInterfaces()?.toList().orEmpty()
    return interfaces
        .filter { it.isUp && !it.isLoopback }
        .flatMap { it.interfaceAddresses }
        .mapNotNull { it.broadcast }
        .toSet() + InetAddress.getByName("255.255.255.255")
}
