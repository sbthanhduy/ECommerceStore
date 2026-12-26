package com.skinet.shop.data

import kotlinx.serialization.json.Json
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import retrofit2.Response
import retrofit2.Retrofit
import retrofit2.converter.kotlinx.serialization.asConverterFactory
import retrofit2.http.Body
import retrofit2.http.DELETE
import retrofit2.http.GET
import retrofit2.http.POST
import retrofit2.http.PUT
import retrofit2.http.Path
import retrofit2.http.Query

interface ShopApi {
    /** Brands and types are comma separated. */
    @GET("api/products")
    suspend fun products(
        @Query("search") search: String?,
        @Query("brands") brands: String?,
        @Query("types") types: String?,
        @Query("sort") sort: String,
        @Query("pageIndex") page: Int,
        @Query("pageSize") pageSize: Int,
    ): Page<Product>

    @GET("api/products/{id}")
    suspend fun product(@Path("id") id: Int): Product

    @GET("api/products/brands")
    suspend fun brands(): List<String>

    @GET("api/products/types")
    suspend fun types(): List<String>

    @GET("api/products/{id}/reviews")
    suspend fun reviews(@Path("id") productId: Int, @Query("pageIndex") page: Int, @Query("pageSize") pageSize: Int): ProductReviews

    @PUT("api/products/{id}/reviews")
    suspend fun saveReview(@Path("id") productId: Int, @Body review: SaveReview)

    @DELETE("api/products/{id}/reviews/{reviewId}")
    suspend fun deleteReview(@Path("id") productId: Int, @Path("reviewId") reviewId: Int)

    @GET("api/tax")
    suspend fun taxes(): TaxInfo

    @GET("api/cart")
    suspend fun cart(@Query("id") id: String): Cart

    @POST("api/cart")
    suspend fun saveCart(@Body cart: Cart): Cart

    @GET("api/coupons/{code}")
    suspend fun coupon(@Path("code") code: String): Coupon

    @GET("api/payments/delivery-methods")
    suspend fun deliveryMethods(): List<DeliveryMethod>

    /** Re-prices the cart on the server and prepares the payment. */
    @POST("api/payments/{cartId}")
    suspend fun preparePayment(@Path("cartId") cartId: String): Cart

    @POST("api/orders")
    suspend fun createOrder(@Body order: CreateOrder): Order

    @GET("api/orders")
    suspend fun orders(): List<Order>

    @GET("api/orders/{id}")
    suspend fun order(@Path("id") id: Int): Order

    @POST("api/orders/{id}/cancel")
    suspend fun cancelOrder(@Path("id") id: Int): Order

    @GET("api/wishlist")
    suspend fun wishlist(): List<Product>

    @PUT("api/wishlist/{id}")
    suspend fun addToWishlist(@Path("id") productId: Int)

    @DELETE("api/wishlist/{id}")
    suspend fun removeFromWishlist(@Path("id") productId: Int)

    @POST("api/login")
    suspend fun login(@Body credentials: Credentials): Tokens

    @POST("api/account/register")
    suspend fun register(@Body registration: Registration)

    /** Has no body when the login is no longer valid. */
    @GET("api/account/user-info")
    suspend fun userInfo(): Response<User>

    @POST("api/account/address")
    suspend fun saveAddress(@Body address: Address): Address

    @POST("api/account/resend-confirmation")
    suspend fun resendConfirmation()

    @POST("api/account/forgot-password")
    suspend fun forgotPassword(@Body request: ForgotPassword)

    @POST("api/account/change-password")
    suspend fun changePassword(@Body request: ChangePassword)

    companion object {
        val json = Json {
            ignoreUnknownKeys = true
            coerceInputValues = true
            explicitNulls = false
        }

        fun create(baseUrl: String, client: OkHttpClient): ShopApi = Retrofit.Builder()
            .baseUrl(baseUrl)
            .client(client)
            .addConverterFactory(json.asConverterFactory("application/json".toMediaType()))
            .build()
            .create(ShopApi::class.java)
    }
}
