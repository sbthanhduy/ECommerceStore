package com.skinet.shop

import com.skinet.shop.data.Cart
import com.skinet.shop.data.CartItem
import com.skinet.shop.data.CartTotals
import com.skinet.shop.data.CountryTax
import com.skinet.shop.data.Coupon
import com.skinet.shop.data.DeliveryMethod
import com.skinet.shop.data.Product
import com.skinet.shop.data.ProductVariant
import com.skinet.shop.data.ShopApi
import com.skinet.shop.data.findVariant
import com.skinet.shop.data.formatCents
import com.skinet.shop.data.formatPercent
import com.skinet.shop.data.serverMessage
import com.skinet.shop.data.toCents
import com.skinet.shop.ui.parseUtc
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.time.Instant

/** The numbers must be the same as in tests/API.Tests/CartTotalsTests.cs and VariantAndTaxTests.cs. */
class PricingTest {
    private val vietnam = CountryTax("VN", "VAT", 8.0, pricesIncludeTax = true)
    private val singapore = CountryTax("SG", "GST", 9.0, pricesIncludeTax = false)
    private val delivery = DeliveryMethod(1, "UPS", "1 day", "Fast", 5.99)

    private fun cart(vararg prices: Double, coupon: Coupon? = null) = Cart(
        "id", prices.mapIndexed { i, price -> CartItem(i, null, null, "p", price, 1, "", "", "") }, coupon = coupon,
    )

    private fun coupon(amountOff: Double? = null, percentOff: Double? = null) = Coupon("c", amountOff, percentOff, "C", "c")

    @Test
    fun `included tax does not change the total`() {
        val totals = CartTotals.calculate(cart(30.0, 20.0), null, vietnam)
        assertEquals(370, totals.tax)
        assertEquals(5000, totals.total)
    }

    @Test
    fun `added tax also applies to delivery`() {
        val totals = CartTotals.calculate(cart(19.99), delivery, singapore)
        assertEquals(234, totals.tax) // 9% of 25.98
        assertEquals(2598 + 234, totals.total)
    }

    @Test
    fun `discounts are rounded to cents and never exceed the subtotal`() {
        assertEquals(200, CartTotals.calculate(cart(19.99, coupon = coupon(percentOff = 10.0)), null, vietnam).discount)
        assertEquals(500, CartTotals.calculate(cart(19.99, coupon = coupon(amountOff = 5.0)), null, vietnam).discount)
        assertEquals(0, CartTotals.calculate(cart(3.0, coupon = coupon(amountOff = 5.0)), null, vietnam).total)
    }

    @Test
    fun `sale prices from the server replace the regular ones`() {
        val product = ShopApi.json.decodeFromString<Product>(
            """{"id":1,"name":"Boots","description":"d","price":20,"salePrice":15,"saleEndsAt":"2026-12-31T17:00:00Z",
                "saleLimit":2,"pictureUrl":"p","type":"t","brand":"b","quantityInStock":10,"variants":[
                {"id":1,"size":"M","colour":"","name":"M","price":20,"salePrice":null,"quantityInStock":5},
                {"id":2,"size":"L","colour":"","name":"L","price":30,"salePrice":15,"quantityInStock":5}]}"""
        )
        assertEquals(15.0, product.currentPrice, 0.0)
        assertEquals(listOf(20.0, 15.0), product.variants.map { it.currentPrice })
        assertEquals(2, product.saleLimit)
    }

    @Test
    fun `prices are converted and shown exactly`() {
        assertEquals(1999, 19.99.toCents())
        assertEquals(29, 0.29.toCents())
        assertEquals("$1,234.50", formatCents(123450))
        assertEquals("8", formatPercent(8.0))
        assertEquals("10", formatPercent(10.0))
        assertEquals("7.5", formatPercent(7.5))
    }

    @Test
    fun `a variant is found by its size and colour`() {
        val product = Product(
            1, "Boots", "", 20.0, "", "", "", 7,
            listOf(ProductVariant(1, "M", "Black", 20.0, 5, "M / Black"), ProductVariant(2, "L", "", 30.0, 2, "L")),
        )
        assertEquals(1, product.findVariant("M", "Black")?.id)
        assertEquals(2, product.findVariant("L", null)?.id)
        assertNull(product.findVariant("M", null))
    }

    @Test
    fun `every kind of server error becomes readable`() {
        assertEquals("Boots is out of stock", serverMessage("""{"statusCode":400,"message":"Boots is out of stock"}"""))
        assertEquals("Invalid voucher code", serverMessage("Invalid voucher code"))
        assertEquals("Invalid voucher code", serverMessage("\"Invalid voucher code\""))
        assertEquals(
            "Too short\nEmail is taken",
            serverMessage("""{"title":"Invalid","errors":{"Password":["Too short"],"Email":["Email is taken"]}}"""),
        )
        assertNull(serverMessage(""))
        assertNull(serverMessage("<html>Bad gateway</html>"))
    }

    @Test
    fun `dates without a time zone are UTC`() {
        val expected = Instant.parse("2026-12-26T12:00:00Z")
        assertEquals(expected, parseUtc("2026-12-26T12:00:00"))
        assertEquals(expected, parseUtc("2026-12-26T12:00:00Z"))
        assertEquals(expected, parseUtc("2026-12-26T19:00:00+07:00"))
    }
}
