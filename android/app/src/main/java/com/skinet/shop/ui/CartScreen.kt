package com.skinet.shop.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.skinet.shop.R
import com.skinet.shop.data.Cart
import com.skinet.shop.data.CartItem
import com.skinet.shop.data.formatPrice
import kotlinx.coroutines.launch

@Composable
fun CartScreen(openProduct: (Int) -> Unit, openShop: () -> Unit, openCheckout: (loggedIn: Boolean) -> Unit) {
    val container = appContainer()
    val cart by container.cart.cart.collectAsStateWithLifecycle()
    val totals by container.cart.totals.collectAsStateWithLifecycle()
    val loggedIn by container.account.loggedIn.collectAsStateWithLifecycle()
    val scope = rememberCoroutineScope()
    var busy by remember { mutableStateOf(false) }

    fun change(action: suspend () -> Unit) {
        if (busy) return
        scope.launch {
            busy = true
            container.tryOrShow(action)
            busy = false
        }
    }
    LaunchedEffect(Unit) { container.tryOrShow { container.cart.load() } }

    Column {
        ShopTopBar(stringResource(R.string.cart))
        val current = cart
        if (current == null || current.items.isEmpty()) {
            MessageScreen(stringResource(R.string.cart_empty), stringResource(R.string.go_shopping), openShop)
            return@Column
        }

        LazyColumn(contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
            items(current.items, key = { "${it.productId}-${it.variantId}" }) { item ->
                CartRow(
                    item = item,
                    busy = busy,
                    onClick = { openProduct(item.productId) },
                    onChange = { by -> change { container.cart.changeQuantity(item, by) } },
                    onRemove = { change { container.cart.remove(item) } },
                )
            }
            item {
                Voucher(
                    cart = current,
                    busy = busy,
                    onApply = { code -> change { container.cart.applyCoupon(code) } },
                    onRemove = { change { container.cart.removeCoupon() } },
                )
            }
            item { totals?.let { OrderSummary(it) } }
            item {
                Button(onClick = { openCheckout(loggedIn) }, Modifier.fillMaxWidth(), enabled = !busy) {
                    Text(stringResource(if (loggedIn) R.string.checkout else R.string.log_in_to_checkout))
                }
            }
        }
    }
}

@Composable
private fun CartRow(item: CartItem, busy: Boolean, onClick: () -> Unit, onChange: (Int) -> Unit, onRemove: () -> Unit) {
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        ProductImage(item.pictureUrl, Modifier.size(88.dp).clickable(onClick = onClick))
        Column(Modifier.weight(1f)) {
            Text(item.productName, Modifier.clickable(onClick = onClick), style = MaterialTheme.typography.titleSmall)
            item.variantName?.let { Text(it, color = MaterialTheme.colorScheme.onSurfaceVariant) }
            Row(verticalAlignment = Alignment.CenterVertically) {
                QuantityStepper(item.quantity, onChange, enabled = !busy)
                Text(formatPrice(item.price), Modifier.weight(1f).padding(start = 8.dp))
                IconButton(onClick = onRemove, enabled = !busy) {
                    Icon(Icons.Default.Delete, stringResource(R.string.remove_item, item.productName))
                }
            }
        }
    }
}

@Composable
private fun Voucher(cart: Cart, busy: Boolean, onApply: (String) -> Unit, onRemove: () -> Unit) {
    val coupon = cart.coupon
    if (coupon != null) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.voucher_applied, coupon.name), Modifier.weight(1f))
            TextButton(onClick = onRemove, enabled = !busy) { Text(stringResource(R.string.remove)) }
        }
        return
    }

    var code by rememberSaveable { mutableStateOf("") }
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        OutlinedTextField(
            code, { code = it }, Modifier.weight(1f),
            label = { Text(stringResource(R.string.voucher_code)) }, singleLine = true,
        )
        TextButton(onClick = { onApply(code.trim()) }, enabled = !busy && code.isNotBlank()) {
            Text(stringResource(R.string.apply))
        }
    }
}
