package com.skinet.shop.data

import java.math.BigDecimal
import java.math.RoundingMode
import java.text.NumberFormat
import java.util.Locale

/**
 * Cart totals in cents, calculated like Core/Pricing/CartTotals.cs on the server. Only for showing them:
 * what the customer pays is always calculated by the server.
 */
data class CartTotals(
    val subtotal: Long,
    val discount: Long,
    val shipping: Long,
    val tax: Long,
    val countryTax: CountryTax?,
) {
    val total get() = subtotal - discount + shipping + if (countryTax?.pricesIncludeTax == false) tax else 0

    companion object {
        fun calculate(cart: Cart, delivery: DeliveryMethod?, countryTax: CountryTax?): CartTotals {
            val subtotal = cart.items.sumOf { it.price.toCents() * it.quantity }
            val discount = cart.coupon?.let { discount(subtotal, it) } ?: 0
            val shipping = delivery?.price?.toCents() ?: 0
            val taxed = subtotal - discount + shipping

            return CartTotals(subtotal, discount, shipping, countryTax?.let { tax(taxed, it) } ?: 0, countryTax)
        }

        private fun discount(subtotal: Long, coupon: Coupon): Long {
            val discount = coupon.amountOff?.toCents()
                ?: coupon.percentOff?.let { divide(subtotal.toBigDecimal() * it.toBigDecimal(), HUNDRED) }
                ?: 0
            return discount.coerceIn(0, subtotal)
        }

        private fun tax(amount: Long, tax: CountryTax): Long {
            val rate = tax.ratePercent.toBigDecimal()
            return divide(amount.toBigDecimal() * rate, if (tax.pricesIncludeTax) HUNDRED + rate else HUNDRED)
        }

        private fun divide(a: BigDecimal, b: BigDecimal) = a.divide(b, 0, RoundingMode.HALF_UP).toLong()

        private val HUNDRED = BigDecimal(100)
    }
}

fun Double.toCents(): Long = toBigDecimal().movePointRight(2).setScale(0, RoundingMode.HALF_UP).toLong()

fun formatCents(cents: Long): String =
    NumberFormat.getCurrencyInstance(Locale.US).format(BigDecimal.valueOf(cents, 2))

fun formatPrice(price: Double): String = formatCents(price.toCents())

/** 8.0 becomes "8", 8.5 stays "8.5". */
fun formatPercent(percent: Double): String = percent.toBigDecimal().stripTrailingZeros().toPlainString()
