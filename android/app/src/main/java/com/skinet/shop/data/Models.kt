package com.skinet.shop.data

import kotlinx.serialization.Serializable

@Serializable
data class Page<T>(val pageIndex: Int, val pageSize: Int, val count: Int, val data: List<T>)

@Serializable
data class Product(
    val id: Int,
    val name: String,
    val description: String,
    /** With variants this is the lowest variant price. */
    val price: Double,
    val pictureUrl: String,
    val type: String,
    val brand: String,
    val quantityInStock: Int,
    val variants: List<ProductVariant> = emptyList(),
    /** The sale is only filled in while it is running. */
    val salePrice: Double? = null,
    val saleEndsAt: String? = null,
    val saleLimit: Int? = null,
) {
    /** What a customer pays now. */
    val currentPrice get() = salePrice ?: price
}

@Serializable
data class ProductVariant(
    val id: Int,
    val size: String = "",
    val colour: String = "",
    val price: Double,
    val quantityInStock: Int,
    val name: String,
    val salePrice: Double? = null,
) {
    val currentPrice get() = salePrice ?: price
}

@Serializable
data class Cart(
    val id: String,
    val items: List<CartItem> = emptyList(),
    val country: String? = null,
    val deliveryMethodId: Int? = null,
    val clientSecret: String? = null,
    val coupon: Coupon? = null,
)

@Serializable
data class CartItem(
    val productId: Int,
    val variantId: Int? = null,
    val variantName: String? = null,
    val productName: String,
    val price: Double,
    val quantity: Int,
    val pictureUrl: String,
    val brand: String,
    val type: String,
) {
    fun isSame(productId: Int, variantId: Int?) = this.productId == productId && this.variantId == variantId
}

@Serializable
data class Coupon(
    val name: String,
    val amountOff: Double? = null,
    val percentOff: Double? = null,
    val promotionCode: String,
    val couponId: String,
)

@Serializable
data class DeliveryMethod(
    val id: Int,
    val shortName: String,
    val deliveryTime: String,
    val description: String,
    val price: Double,
)

@Serializable
data class TaxInfo(val defaultCountry: String, val countries: List<CountryTax>) {
    fun forCountry(country: String?) = countries.find { it.country == (country ?: defaultCountry) }
}

@Serializable
data class CountryTax(val country: String, val name: String, val ratePercent: Double, val pricesIncludeTax: Boolean)

@Serializable
data class User(
    val firstName: String? = null,
    val lastName: String? = null,
    val email: String,
    val emailConfirmed: Boolean = false,
    val address: Address? = null,
) {
    val fullName get() = listOfNotNull(firstName, lastName).joinToString(" ").trim()
}

@Serializable
data class Address(
    val line1: String,
    val line2: String? = null,
    val city: String,
    val state: String,
    val postalCode: String,
    val country: String,
)

@Serializable
data class ShippingAddress(
    val name: String,
    val line1: String,
    val line2: String? = null,
    val city: String,
    val state: String,
    val postalCode: String,
    val country: String,
)

@Serializable
data class CreateOrder(val cartId: String, val deliveryMethodId: Int, val shippingAddress: ShippingAddress)

@Serializable
data class Order(
    val id: Int,
    val orderDate: String,
    val shippingAddress: ShippingAddress,
    val deliveryMethod: String,
    val shippingPrice: Double,
    val paymentSummary: PaymentSummary? = null,
    val orderItems: List<OrderItem>,
    val subtotal: Double,
    val discount: Double = 0.0,
    val taxName: String? = null,
    val taxPercent: Double = 0.0,
    val taxAmount: Double = 0.0,
    val taxIncluded: Boolean = false,
    val status: String,
    val total: Double,
    val refundedAmount: Double = 0.0,
    val carrier: String? = null,
    val trackingNumber: String? = null,
) {
    val isUnpaid get() = status == "Pending" || status == "PaymentFailed"

    /** The server has the last word, this only decides whether to show the button. */
    val canCancel get() = isUnpaid || status == "PaymentReceived"
}

@Serializable
data class PaymentSummary(val last4: String, val brand: String, val expMonth: Int, val expYear: Int)

@Serializable
data class OrderItem(
    val productId: Int,
    val variantName: String? = null,
    val productName: String,
    val pictureUrl: String,
    val price: Double,
    val quantity: Int,
)

@Serializable
data class ProductReviews(
    val averageRating: Double,
    val count: Int,
    val canReview: Boolean,
    val reviews: List<Review>,
)

@Serializable
data class Review(
    val id: Int,
    val authorName: String,
    val rating: Int,
    val comment: String,
    val createdAt: String,
    val isMine: Boolean,
)

@Serializable
data class SaveReview(val rating: Int, val comment: String)

@Serializable
data class Credentials(val email: String, val password: String)

@Serializable
data class RefreshRequest(val refreshToken: String)

@Serializable
data class Tokens(val accessToken: String, val refreshToken: String, val expiresIn: Long)

@Serializable
data class Registration(val firstName: String, val lastName: String, val email: String, val password: String)

@Serializable
data class ForgotPassword(val email: String)

@Serializable
data class ChangePassword(val currentPassword: String, val newPassword: String)

val Product.sizes get() = variants.map { it.size }.filter { it.isNotEmpty() }.distinct()
val Product.colours get() = variants.map { it.colour }.filter { it.isNotEmpty() }.distinct()

/** Null when this combination doesn't exist, or when a choice is still missing. */
fun Product.findVariant(size: String?, colour: String?) =
    variants.find { it.size == size.orEmpty() && it.colour == colour.orEmpty() }
