package com.skinet.shop.data

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import okhttp3.HttpUrl.Companion.toHttpUrl
import okhttp3.Interceptor
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.Response
import java.io.IOException

/** Small values that survive an app restart. */
interface KeyValueStore {
    operator fun get(key: String): String?

    /** Null removes the key. */
    operator fun set(key: String, value: String?)
}

class TokenStore(private val store: KeyValueStore, private val now: () -> Long = System::currentTimeMillis) {
    private val _loggedIn = MutableStateFlow(store[REFRESH] != null)
    val loggedIn: StateFlow<Boolean> = _loggedIn.asStateFlow()

    val accessToken get() = store[ACCESS]
    val refreshToken get() = store[REFRESH]

    // A minute early, so a token doesn't expire while a request is on its way
    val isExpired get() = now() > (store[EXPIRES]?.toLongOrNull() ?: 0) - 60_000

    fun save(tokens: Tokens) {
        store[ACCESS] = tokens.accessToken
        store[REFRESH] = tokens.refreshToken
        store[EXPIRES] = (now() + tokens.expiresIn * 1000).toString()
        _loggedIn.value = true
    }

    fun clear() {
        listOf(ACCESS, REFRESH, EXPIRES).forEach { store[it] = null }
        _loggedIn.value = false
    }

    private companion object {
        const val ACCESS = "access_token"
        const val REFRESH = "refresh_token"
        const val EXPIRES = "token_expires_at"
    }
}

/**
 * Adds the login to every request and renews it when it has expired. Renewing beforehand matters: public
 * pages answer an expired login as if nobody was logged in, instead of with an error.
 */
class LoginInterceptor(baseUrl: String, private val tokens: TokenStore) : Interceptor {
    private val refreshUrl = baseUrl.toHttpUrl().resolve("api/refresh")!!
    private val refreshClient = OkHttpClient()

    override fun intercept(chain: Interceptor.Chain): Response {
        val request = chain.request()
        if (request.url.encodedPath.endsWith("/api/login")) return chain.proceed(request)

        var token = tokens.accessToken
        if (token != null && tokens.isExpired) token = refresh(token)
        if (token == null) return chain.proceed(request)

        val response = chain.proceed(request.withToken(token))
        if (response.code != 401) return response

        // For example after a password change on another device
        val newToken = refresh(token) ?: return response
        response.close()
        return chain.proceed(request.withToken(newToken))
    }

    private fun Request.withToken(token: String) = newBuilder().header("Authorization", "Bearer $token").build()

    /** Returns the new access token, or null when the customer has to log in again. */
    @Synchronized
    private fun refresh(oldToken: String): String? {
        // Another request was faster
        if (tokens.accessToken != oldToken) return tokens.accessToken
        val refreshToken = tokens.refreshToken ?: return null

        val body = ShopApi.json.encodeToString(RefreshRequest(refreshToken))
            .toRequestBody("application/json".toMediaType())

        refreshClient.newCall(Request.Builder().url(refreshUrl).post(body).build()).execute().use { response ->
            if (response.code == 401) {
                tokens.clear()
                return null
            }
            // A server problem is no reason to log anybody out
            if (!response.isSuccessful) throw IOException("Login could not be renewed: ${response.code}")

            val new = ShopApi.json.decodeFromString<Tokens>(response.body.string())
            tokens.save(new)
            return new.accessToken
        }
    }
}
