package com.skinet.shop

import android.app.Application
import android.content.Context
import androidx.core.content.edit
import com.skinet.shop.data.AccountRepository
import com.skinet.shop.data.CartRepository
import com.skinet.shop.data.ErrorTexts
import com.skinet.shop.data.KeyValueStore
import com.skinet.shop.data.LoginInterceptor
import com.skinet.shop.data.ShopApi
import com.skinet.shop.data.TokenStore
import com.skinet.shop.data.WishlistRepository
import com.stripe.android.PaymentConfiguration
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.receiveAsFlow
import kotlinx.coroutines.launch
import okhttp3.OkHttpClient
import java.util.concurrent.TimeUnit

class ShopApp : Application() {
    lateinit var container: AppContainer
        private set

    override fun onCreate() {
        super.onCreate()
        PaymentConfiguration.init(this, BuildConfig.STRIPE_KEY)
        container = AppContainer(this)
    }
}

/** Everything that lives as long as the app. */
class AppContainer(context: Context) {
    val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)

    private val store = PreferencesStore(context)
    private val tokens = TokenStore(store)
    private val client = OkHttpClient.Builder()
        .addInterceptor(LoginInterceptor(BuildConfig.API_URL, tokens))
        .readTimeout(30, TimeUnit.SECONDS)
        .build()

    val api = ShopApi.create(BuildConfig.API_URL, client)
    val account = AccountRepository(api, tokens)
    val cart = CartRepository(api, store, scope)
    val wishlist = WishlistRepository(api)
    val errors = ErrorTexts(context)

    private val _messages = Channel<String>(Channel.BUFFERED)
    /** Short texts to show at the bottom of the screen. */
    val messages = _messages.receiveAsFlow()

    init {
        scope.launch {
            account.loggedIn.collect { loggedIn ->
                if (loggedIn) {
                    tryQuietly { account.loadUser() }
                    tryQuietly { wishlist.load() }
                } else {
                    // Also when the server ended the login
                    account.logout()
                    wishlist.forget()
                }
            }
        }
    }

    fun show(message: String) {
        _messages.trySend(message)
    }

    /** Runs an action and shows its error, if any. Returns whether it worked. */
    suspend fun tryOrShow(action: suspend () -> Unit): Boolean = try {
        action()
        true
    } catch (e: CancellationException) {
        throw e
    } catch (e: Exception) {
        show(errors.of(e))
        false
    }

    /** For work in the background that the customer didn't ask for. */
    private suspend fun tryQuietly(action: suspend () -> Unit) {
        try {
            action()
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
        }
    }

    /** Seeded products have a path, uploaded ones a full address. */
    fun imageUrl(url: String) =
        if (url.startsWith("http")) url else BuildConfig.API_URL.trimEnd('/') + "/" + url.trimStart('/')
}

private class PreferencesStore(context: Context) : KeyValueStore {
    private val preferences = context.getSharedPreferences("shop", Context.MODE_PRIVATE)

    override fun get(key: String): String? = preferences.getString(key, null)

    override fun set(key: String, value: String?) = preferences.edit { putString(key, value) }
}
