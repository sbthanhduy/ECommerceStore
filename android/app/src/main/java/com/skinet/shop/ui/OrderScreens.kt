package com.skinet.shop.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.ListItem
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.lifecycle.ViewModel
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.viewModelScope
import com.skinet.shop.AppContainer
import com.skinet.shop.R
import com.skinet.shop.data.Order
import com.skinet.shop.data.formatPrice
import com.skinet.shop.data.toCents
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

class OrdersViewModel(private val container: AppContainer) : ViewModel() {
    var orders by mutableStateOf<Load<List<Order>>>(Load.Loading)
        private set

    fun load() {
        viewModelScope.launch {
            try {
                orders = Load.Ready(container.api.orders())
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                orders = Load.Failed(container.errors.of(e))
            }
        }
    }
}

@Composable
fun OrdersScreen(onBack: () -> Unit, openOrder: (Int) -> Unit) {
    val model = shopViewModel { OrdersViewModel(it) }
    // Also when returning from an order, which may have been cancelled
    LifecycleResumeEffect(Unit) {
        model.load()
        onPauseOrDispose { }
    }

    Column {
        ShopTopBar(stringResource(R.string.orders), onBack)
        LoadContent(model.orders, model::load) { orders ->
            if (orders.isEmpty()) return@LoadContent MessageScreen(stringResource(R.string.no_orders))
            LazyColumn {
                items(orders, key = { it.id }) { order ->
                    ListItem(
                        headlineContent = { Text(stringResource(R.string.order_number, order.id)) },
                        supportingContent = { Text("${formatDate(order.orderDate)} · ${stringResource(statusName(order.status))}") },
                        trailingContent = { Text(formatPrice(order.total), style = MaterialTheme.typography.titleMedium) },
                        modifier = Modifier.clickable { openOrder(order.id) },
                    )
                    HorizontalDivider()
                }
            }
        }
    }
}

class OrderViewModel(private val container: AppContainer, private val id: Int, justPaid: Boolean) : ViewModel() {
    var order by mutableStateOf<Load<Order>>(Load.Loading)
        private set
    var busy by mutableStateOf(false)
        private set

    /** Stripe tells our server about the payment, that takes a moment. */
    var waitingForPayment by mutableStateOf(justPaid)
        private set

    init {
        load()
    }

    fun load() {
        viewModelScope.launch {
            order = Load.Loading
            try {
                var current = container.api.order(id)
                order = Load.Ready(current)
                var attempts = 0
                while (waitingForPayment && current.isUnpaid && attempts++ < 20) {
                    delay(1500)
                    current = container.api.order(id)
                    order = Load.Ready(current)
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                order = Load.Failed(container.errors.of(e))
            }
            waitingForPayment = false
        }
    }

    fun cancel() {
        if (busy) return
        viewModelScope.launch {
            busy = true
            container.tryOrShow { order = Load.Ready(container.api.cancelOrder(id)) }
            busy = false
        }
    }
}

@Composable
fun OrderScreen(id: Int, justPaid: Boolean, onBack: () -> Unit) {
    val model = shopViewModel { OrderViewModel(it, id, justPaid) }

    Column {
        ShopTopBar(stringResource(R.string.order_number, id), onBack)
        LoadContent(model.order, model::load) { order ->
            Column(
                Modifier.verticalScroll(rememberScrollState()).padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                when {
                    model.waitingForPayment && order.isUnpaid -> {
                        Text(stringResource(R.string.confirming_payment))
                        LinearProgressIndicator(Modifier.fillMaxWidth())
                    }
                    justPaid && order.isUnpaid -> Text(stringResource(R.string.payment_takes_longer))
                    justPaid && order.status == "PaymentReceived" ->
                        Text(stringResource(R.string.thank_you), style = MaterialTheme.typography.headlineSmall)
                }
                OrderDetails(order)
                if (order.canCancel && !model.waitingForPayment) CancelButton(order, model.busy, model::cancel)
            }
        }
    }
}

@Composable
private fun CancelButton(order: Order, busy: Boolean, onCancel: () -> Unit) {
    var asking by rememberSaveable { mutableStateOf(false) }

    OutlinedButton(onClick = { asking = true }, Modifier.fillMaxWidth(), enabled = !busy) {
        Text(stringResource(R.string.cancel_order))
    }
    if (asking) {
        AlertDialog(
            onDismissRequest = { asking = false },
            title = { Text(stringResource(R.string.cancel_order_question)) },
            text = {
                if (!order.isUnpaid) Text(stringResource(R.string.cancel_order_refund, formatPrice(order.total)))
            },
            confirmButton = {
                Button(onClick = { asking = false; onCancel() }) { Text(stringResource(R.string.cancel_order)) }
            },
            dismissButton = { TextButton(onClick = { asking = false }) { Text(stringResource(R.string.keep_order)) } },
        )
    }
}

@Composable
private fun OrderDetails(order: Order) {
    val muted = MaterialTheme.colorScheme.onSurfaceVariant

    Text(stringResource(statusName(order.status)), style = MaterialTheme.typography.titleLarge)
    Text(formatDate(order.orderDate), color = muted)
    if (order.trackingNumber != null) {
        SelectionContainer { Text(stringResource(R.string.tracking, order.carrier.orEmpty(), order.trackingNumber)) }
    }

    order.orderItems.forEach { item ->
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            ProductImage(item.pictureUrl, Modifier.size(64.dp))
            Column(Modifier.weight(1f)) {
                Text(item.productName)
                item.variantName?.let { Text(it, color = muted) }
                Text("${item.quantity} × ${formatPrice(item.price)}", color = muted)
            }
        }
    }

    Column {
        PriceRow(stringResource(R.string.subtotal), order.subtotal.toCents())
        if (order.discount > 0) PriceRow(stringResource(R.string.discount), -order.discount.toCents())
        PriceRow(stringResource(R.string.delivery_fee), order.shippingPrice.toCents())
        order.taxName?.let { PriceRow(taxLabel(it, order.taxPercent, order.taxIncluded), order.taxAmount.toCents()) }
        PriceRow(stringResource(R.string.total), order.total.toCents(), bold = true)
        if (order.refundedAmount > 0) PriceRow(stringResource(R.string.refunded), order.refundedAmount.toCents())
    }

    val address = order.shippingAddress
    Text(stringResource(R.string.delivery_address), style = MaterialTheme.typography.titleMedium)
    Text(
        listOfNotNull(
            address.name, address.line1, address.line2, "${address.city}, ${address.state} ${address.postalCode}", address.country,
        ).joinToString("\n")
    )
    Text(order.deliveryMethod, color = muted)

    order.paymentSummary?.let {
        Text(stringResource(R.string.payment), style = MaterialTheme.typography.titleMedium)
        Text(stringResource(R.string.card, it.brand.uppercase(), it.last4))
    }
}

private fun statusName(status: String) = when (status) {
    "Pending" -> R.string.status_pending
    "PaymentReceived" -> R.string.status_paid
    "PaymentFailed" -> R.string.status_payment_failed
    "PaymentMismatch" -> R.string.status_checking
    "Refunded" -> R.string.status_refunded
    "Shipped" -> R.string.status_shipped
    "Delivered" -> R.string.status_delivered
    "Cancelled" -> R.string.status_cancelled
    else -> R.string.status_unknown
}
