package com.lecturecompanion.core.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class ServerAddressTest {

    @Test
    fun `plain host defaults to https 443`() {
        val result = ServerAddress.parse("192.168.1.134")
        assertTrue(result is ServerAddressResult.Valid)
        result as ServerAddressResult.Valid
        assertEquals("https://192.168.1.134", result.baseUrl)
        assertEquals(443, result.port)
        assertTrue(result.secure)
    }

    @Test
    fun `explicit port is preserved`() {
        val result = ServerAddress.parse("https://192.168.1.134:18443")
        result as ServerAddressResult.Valid
        assertEquals("https://192.168.1.134:18443", result.baseUrl)
        assertEquals(18443, result.port)
    }

    @Test
    fun `http is parsed but flagged insecure`() {
        val result = ServerAddress.parse("http://lecturecompanion.lan:8080")
        result as ServerAddressResult.Valid
        assertEquals("lecturecompanion.lan", result.host)
        assertEquals(false, result.secure)
    }

    @Test
    fun `trailing path is ignored`() {
        val result = ServerAddress.parse("https://lecturecompanion.lan:18443/api/v1")
        result as ServerAddressResult.Valid
        assertEquals("https://lecturecompanion.lan:18443", result.baseUrl)
    }

    @Test
    fun `empty address is rejected`() {
        assertTrue(ServerAddress.parse("   ") is ServerAddressResult.Invalid)
    }

    @Test
    fun `invalid port is rejected`() {
        assertTrue(ServerAddress.parse("host:notaport") is ServerAddressResult.Invalid)
        assertTrue(ServerAddress.parse("host:70000") is ServerAddressResult.Invalid)
    }

    @Test
    fun `wildcard bind address is rejected`() {
        assertTrue(ServerAddress.parse("0.0.0.0") is ServerAddressResult.Invalid)
    }
}
