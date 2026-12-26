package com.skinet.shop

import com.skinet.shop.data.CartRepository
import com.skinet.shop.data.Credentials
import com.skinet.shop.data.KeyValueStore
import com.skinet.shop.data.LoginInterceptor
import com.skinet.shop.data.Product
import com.skinet.shop.data.ShopApi
import com.skinet.shop.data.TokenStore
import com.skinet.shop.data.Tokens
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.cancel
import kotlinx.coroutines.runBlocking
import mockwebserver3.Dispatcher
import mockwebserver3.MockResponse
import mockwebserver3.MockWebServer
import mockwebserver3.RecordedRequest
import okhttp3.OkHttpClient
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Before
import org.junit.Test
import java.io.IOException
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.CopyOnWriteArrayList

class NetworkTest {
    private val server = MockWebServer()
    private val store = object : KeyValueStore {
        private val values = ConcurrentHashMap<String, String>()
        override fun get(key: String) = values[key]
        override fun set(key: String, value: String?) {
            if (value == null) values.remove(key) else values[key] = value
        }
    }
    private val tokens = TokenStore(store)
    private val requests = CopyOnWriteArrayList<String>()
    private lateinit var api: ShopApi

    /** The only access token the server accepts. */
    private var validToken = "new"
    private var refreshStatus = 200
    private var savedCart = ""

    @Before
    fun start() {
        server.dispatcher = object : Dispatcher() {
            override fun dispatch(request: RecordedRequest): MockResponse {
                val login = request.headers["Authorization"]
                requests += "${request.method} ${request.url.encodedPath} ${login ?: "-"}"
                return when (request.url.encodedPath) {
                    "/api/refresh" -> json(refreshStatus, """{"accessToken":"new","refreshToken":"r2","expiresIn":3600}""")
                    "/api/login" -> json(200, """{"accessToken":"new","refreshToken":"r1","expiresIn":3600}""")
                    "/api/cart" -> {
                        if (request.method == "POST") savedCart = request.body!!.utf8()
                        json(200, savedCart)
                    }
                    else -> if (login == "Bearer $validToken") json(200, "[]") else json(401, "")
                }
            }
        }
        server.start()
        val url = server.url("/").toString()
        api = ShopApi.create(url, OkHttpClient.Builder().addInterceptor(LoginInterceptor(url, tokens)).build())
    }

    @After
    fun stop() = server.close()

    private fun json(status: Int, body: String) = MockResponse.Builder().code(status).body(body).build()

    private fun logIn(expiresIn: Long) = tokens.save(Tokens("old", "r1", expiresIn))

    @Test
    fun `an expired login is renewed before the request`() = runBlocking {
        logIn(expiresIn = 0)
        api.orders()

        assertEquals(listOf("POST /api/refresh -", "GET /api/orders Bearer new"), requests)
        assertEquals("r2", tokens.refreshToken)
    }

    @Test
    fun `a rejected login is renewed once and the request repeated`() = runBlocking {
        logIn(expiresIn = 3600)
        api.orders()

        assertEquals(
            listOf("GET /api/orders Bearer old", "POST /api/refresh -", "GET /api/orders Bearer new"), requests,
        )
    }

    @Test
    fun `requests at the same time renew the login only once`() = runBlocking {
        logIn(expiresIn = 0)
        List(5) { async(Dispatchers.IO) { api.orders() } }.awaitAll()

        assertEquals(1, requests.count { "refresh" in it })
        assertEquals(5, requests.count { it == "GET /api/orders Bearer new" })
    }

    @Test
    fun `the customer is logged out when the login can't be renewed`() = runBlocking {
        refreshStatus = 401
        logIn(expiresIn = 3600)
        try {
            api.orders()
            fail("Expected an error")
        } catch (_: retrofit2.HttpException) {
        }
        assertFalse(tokens.loggedIn.value)
        assertNull(tokens.accessToken)
    }

    @Test
    fun `a server problem doesn't log anybody out`() = runBlocking {
        refreshStatus = 500
        logIn(expiresIn = 0)
        try {
            api.orders()
            fail("Expected an error")
        } catch (_: IOException) {
        }
        assertTrue(tokens.loggedIn.value)
    }

    @Test
    fun `logging in doesn't send an old login`() = runBlocking {
        logIn(expiresIn = 0)
        api.login(Credentials("a@b.c", "x"))

        assertEquals(listOf("POST /api/login -"), requests)
    }

    @Test
    fun `quick taps are all counted`() = runBlocking {
        val scope = CoroutineScope(Dispatchers.Default)
        val cart = CartRepository(api, store, scope)
        val boots = Product(1, "Boots", "", 20.0, "p", "t", "b", 10)

        List(5) { async(Dispatchers.IO) { cart.add(boots, null, 1) } }.awaitAll()

        val item = cart.cart.value!!.items.single()
        assertEquals(5, item.quantity)

        cart.changeQuantity(item, -5)
        assertTrue(cart.cart.value!!.items.isEmpty())
        scope.cancel()
    }
}
