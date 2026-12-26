package com.skinet.shop.data

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.util.UUID

class AccountRepository(private val api: ShopApi, private val tokens: TokenStore) {
    val loggedIn = tokens.loggedIn

    private val _user = MutableStateFlow<User?>(null)
    val user: StateFlow<User?> = _user.asStateFlow()

    suspend fun login(email: String, password: String) {
        tokens.save(api.login(Credentials(email, password)))
    }

    suspend fun register(registration: Registration) {
        api.register(registration)
        login(registration.email, registration.password)
    }

    suspend fun loadUser() {
        if (!tokens.loggedIn.value) return
        _user.value = api.userInfo().body()
    }

    suspend fun saveAddress(address: Address) {
        val saved = api.saveAddress(address)
        _user.update { it?.copy(address = saved) }
    }

    fun logout() {
        tokens.clear()
        _user.value = null
    }
}

class CartRepository(private val api: ShopApi, private val store: KeyValueStore, scope: CoroutineScope) {
    private val _cart = MutableStateFlow<Cart?>(null)
    val cart: StateFlow<Cart?> = _cart.asStateFlow()

    private val _taxes = MutableStateFlow<TaxInfo?>(null)
    val taxes: StateFlow<TaxInfo?> = _taxes.asStateFlow()

    private val _deliveryMethods = MutableStateFlow<List<DeliveryMethod>>(emptyList())
    val deliveryMethods: StateFlow<List<DeliveryMethod>> = _deliveryMethods.asStateFlow()

    val totals: StateFlow<CartTotals?> = combine(cart, taxes, deliveryMethods) { cart, taxes, methods ->
        cart?.let {
            CartTotals.calculate(it, methods.find { method -> method.id == it.deliveryMethodId }, taxes?.forCountry(it.country))
        }
    }.stateIn(scope, SharingStarted.Eagerly, null)

    // One change at a time, otherwise quick taps would overwrite each other
    private val mutex = Mutex()

    suspend fun load() = mutex.withLock {
        if (_taxes.value == null) _taxes.value = api.taxes()
        if (_deliveryMethods.value.isEmpty()) _deliveryMethods.value = api.deliveryMethods()
        store[CART_ID]?.let { _cart.value = api.cart(it) }
    }

    suspend fun add(product: Product, variant: ProductVariant?, quantity: Int) = change { cart ->
        val existing = cart.items.find { it.isSame(product.id, variant?.id) }

        if (existing != null) {
            cart.copy(items = cart.items.map { if (it === existing) it.copy(quantity = it.quantity + quantity) else it })
        } else {
            cart.copy(
                items = cart.items + CartItem(
                    productId = product.id,
                    variantId = variant?.id,
                    variantName = variant?.name,
                    productName = product.name,
                    price = variant?.currentPrice ?: product.currentPrice,
                    quantity = quantity,
                    pictureUrl = product.pictureUrl,
                    brand = product.brand,
                    type = product.type,
                )
            )
        }
    }

    /** A quantity of 0 removes the item. */
    suspend fun changeQuantity(item: CartItem, by: Int) = change { cart ->
        cart.copy(
            items = cart.items.map {
                if (it.isSame(item.productId, item.variantId)) it.copy(quantity = it.quantity + by) else it
            }.filter { it.quantity > 0 }
        )
    }

    suspend fun remove(item: CartItem) = change { cart ->
        cart.copy(items = cart.items.filterNot { it.isSame(item.productId, item.variantId) })
    }

    suspend fun applyCoupon(code: String) {
        val coupon = api.coupon(code)
        change { it.copy(coupon = coupon) }
    }

    suspend fun removeCoupon() = change { it.copy(coupon = null) }

    suspend fun setDelivery(methodId: Int) = change { it.copy(deliveryMethodId = methodId) }

    suspend fun setCountry(country: String) = change { it.copy(country = country) }

    /** Takes over the server's prices. */
    suspend fun preparePayment(): Cart = mutex.withLock {
        val cart = api.preparePayment(checkNotNull(_cart.value).id)
        _cart.value = cart
        cart
    }

    /** After paying. The server deletes its copy itself. */
    fun forget() {
        store[CART_ID] = null
        _cart.value = null
    }

    private suspend fun change(edit: (Cart) -> Cart) = mutex.withLock {
        // The id is the only protection of a cart, so it must not be guessable
        val cart = _cart.value ?: store[CART_ID]?.let { api.cart(it) } ?: Cart(UUID.randomUUID().toString())
        val changed = edit(cart)
        if (changed == cart) return@withLock

        val saved = api.saveCart(changed)
        store[CART_ID] = saved.id
        _cart.value = saved
    }

    private companion object {
        const val CART_ID = "cart_id"
    }
}

class WishlistRepository(private val api: ShopApi) {
    /** Null until it has been loaded, newest first. */
    private val _products = MutableStateFlow<List<Product>?>(null)
    val products: StateFlow<List<Product>?> = _products.asStateFlow()

    suspend fun load() {
        _products.value = api.wishlist()
    }

    suspend fun toggle(product: Product) {
        if (_products.value.orEmpty().any { it.id == product.id }) {
            api.removeFromWishlist(product.id)
            _products.update { list -> list?.filterNot { it.id == product.id } }
        } else {
            api.addToWishlist(product.id)
            _products.update { listOf(product) + it.orEmpty() }
        }
    }

    fun forget() {
        _products.value = null
    }
}
