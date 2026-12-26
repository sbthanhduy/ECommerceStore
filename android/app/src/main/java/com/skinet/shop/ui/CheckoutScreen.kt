package com.skinet.shop.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.FilterChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentType
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.autofill.ContentType
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.unit.dp
import androidx.lifecycle.SavedStateHandle
import androidx.lifecycle.ViewModel
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.createSavedStateHandle
import androidx.lifecycle.viewModelScope
import com.skinet.shop.AppContainer
import com.skinet.shop.R
import com.skinet.shop.data.Address
import com.skinet.shop.data.CreateOrder
import com.skinet.shop.data.DeliveryMethod
import com.skinet.shop.data.ShippingAddress
import com.skinet.shop.data.formatCents
import com.skinet.shop.data.formatPrice
import com.skinet.shop.data.toCents
import com.stripe.android.paymentsheet.PaymentSheet
import com.stripe.android.paymentsheet.PaymentSheetResult
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import java.util.Locale

data class AddressForm(
    val name: String = "",
    val line1: String = "",
    val line2: String = "",
    val city: String = "",
    val state: String = "",
    val postalCode: String = "",
    val country: String = "",
) {
    val isComplete get() = listOf(name, line1, city, state, postalCode, country).none { it.isBlank() }

    fun toShippingAddress() = ShippingAddress(
        name.trim(), line1.trim(), line2.trim().ifEmpty { null }, city.trim(), state.trim(), postalCode.trim(), country,
    )

    fun toAddress() = toShippingAddress().run { Address(line1, line2, city, state, postalCode, country) }
}

class CheckoutViewModel(private val container: AppContainer, private val saved: SavedStateHandle) : ViewModel() {
    var form by mutableStateOf(AddressForm())
    var saveAddress by mutableStateOf(false)
    var busy by mutableStateOf(false)
        private set

    /** The secret of a payment that the screen should start. */
    var paymentToStart by mutableStateOf<String?>(null)
        private set

    init {
        viewModelScope.launch { container.tryOrShow { container.cart.load() } }
        viewModelScope.launch {
            val user = container.account.user.filterNotNull().first()
            val address = user.address
            // Not when the customer already started typing
            if (form != AddressForm(country = form.country)) return@launch
            form = AddressForm(name = user.fullName, country = form.country)
            if (address != null && isSoldTo(address.country)) {
                form = AddressForm(
                    user.fullName, address.line1, address.line2.orEmpty(), address.city, address.state,
                    address.postalCode, address.country,
                )
            }
        }
        viewModelScope.launch {
            val taxes = container.cart.taxes.filterNotNull().first()
            if (form.country.isEmpty()) form = form.copy(country = taxes.defaultCountry)
        }
    }

    private suspend fun isSoldTo(country: String) =
        container.cart.taxes.filterNotNull().first().forCountry(country) != null

    fun chooseCountry(country: String) {
        form = form.copy(country = country)
        run { container.cart.setCountry(country) }
    }

    fun chooseDelivery(method: DeliveryMethod) = run { container.cart.setDelivery(method.id) }

    /** Saves the order first and charges afterwards, so there is never a payment without an order. */
    fun pay(shownTotal: Long, priceChanged: String) = run {
        val deliveryId = checkNotNull(container.cart.cart.value?.deliveryMethodId)

        if (saveAddress) container.account.saveAddress(form.toAddress())
        container.cart.setCountry(form.country)

        val cart = container.cart.preparePayment()
        val order = container.api.createOrder(CreateOrder(cart.id, deliveryId, form.toShippingAddress()))

        if (order.total.toCents() != shownTotal) {
            container.show(priceChanged)
            return@run
        }

        saved[ORDER_ID] = order.id
        paymentToStart = checkNotNull(cart.clientSecret)
    }

    fun paymentStarted() {
        paymentToStart = null
    }

    fun paymentFinished(result: PaymentSheetResult, onPaid: (Int) -> Unit) {
        when (result) {
            is PaymentSheetResult.Completed -> {
                container.cart.forget()
                saved.get<Int>(ORDER_ID)?.let(onPaid)
            }
            // The order stays unpaid and is used again for the next attempt
            is PaymentSheetResult.Canceled -> Unit
            is PaymentSheetResult.Failed ->
                container.show(result.error.localizedMessage ?: container.errors.of(result.error))
        }
    }

    private fun run(action: suspend () -> Unit) {
        if (busy) return
        viewModelScope.launch {
            busy = true
            container.tryOrShow(action)
            busy = false
        }
    }

    private companion object {
        const val ORDER_ID = "order_id"
    }
}

@Composable
fun CheckoutScreen(onBack: () -> Unit, onPaid: (orderId: Int) -> Unit) {
    val container = appContainer()
    val model = shopViewModel { CheckoutViewModel(it, createSavedStateHandle()) }
    val cart by container.cart.cart.collectAsStateWithLifecycle()
    val totals by container.cart.totals.collectAsStateWithLifecycle()
    val taxes by container.cart.taxes.collectAsStateWithLifecycle()
    val methods by container.cart.deliveryMethods.collectAsStateWithLifecycle()

    val storeName = stringResource(R.string.app_name)
    val paymentSheet = remember { PaymentSheet.Builder { model.paymentFinished(it, onPaid) } }.build()
    LaunchedEffect(model.paymentToStart) {
        val secret = model.paymentToStart ?: return@LaunchedEffect
        model.paymentStarted()
        paymentSheet.presentWithPaymentIntent(secret, PaymentSheet.Configuration.Builder(storeName).build())
    }

    Column {
        ShopTopBar(stringResource(R.string.checkout), onBack)
        val current = cart
        val sum = totals
        if (current == null || current.items.isEmpty() || sum == null) {
            MessageScreen(stringResource(R.string.cart_empty))
            return@Column
        }

        Column(
            Modifier.verticalScroll(rememberScrollState()).padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Text(stringResource(R.string.delivery_address), style = MaterialTheme.typography.titleLarge)
            AddressFields(model.form, taxes?.countries.orEmpty().map { it.country }, { model.form = it }, model::chooseCountry)
            Row(
                Modifier.fillMaxWidth().toggleable(model.saveAddress, role = Role.Checkbox) { model.saveAddress = it },
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Checkbox(model.saveAddress, onCheckedChange = null, Modifier.padding(12.dp))
                Text(stringResource(R.string.save_address))
            }

            Text(stringResource(R.string.delivery_method), style = MaterialTheme.typography.titleLarge)
            methods.sortedByDescending { it.price }.forEach { method ->
                val selected = method.id == current.deliveryMethodId
                Row(
                    Modifier.fillMaxWidth()
                        .selectable(selected, enabled = !model.busy, role = Role.RadioButton) { model.chooseDelivery(method) }
                        .padding(vertical = 8.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp),
                ) {
                    RadioButton(selected, onClick = null)
                    Column(Modifier.weight(1f)) {
                        Text("${method.shortName} · ${method.deliveryTime}")
                        Text(method.description, color = MaterialTheme.colorScheme.onSurfaceVariant)
                    }
                    Text(formatPrice(method.price))
                }
            }

            Text(stringResource(R.string.your_order), style = MaterialTheme.typography.titleLarge)
            current.items.forEach {
                PriceRow(
                    "${it.quantity} × ${it.productName}" + it.variantName?.let { name -> " ($name)" }.orEmpty(),
                    it.price.toCents() * it.quantity,
                )
            }
            OrderSummary(sum)

            val hint = when {
                !model.form.isComplete -> R.string.complete_address
                current.deliveryMethodId == null -> R.string.choose_delivery
                else -> null
            }
            if (hint != null) Text(stringResource(hint), color = MaterialTheme.colorScheme.onSurfaceVariant)

            val priceChanged = stringResource(R.string.price_changed)
            Button(
                onClick = { model.pay(sum.total, priceChanged) },
                enabled = hint == null && !model.busy,
                modifier = Modifier.fillMaxWidth(),
            ) { Text(stringResource(R.string.pay, formatCents(sum.total))) }
        }
    }
}

@Composable
private fun AddressFields(
    form: AddressForm, countries: List<String>, onChange: (AddressForm) -> Unit, onCountry: (String) -> Unit,
) {
    @Composable
    fun Field(label: Int, value: String, type: ContentType, change: (String) -> Unit) {
        OutlinedTextField(
            value, change, Modifier.fillMaxWidth().semantics { contentType = type },
            label = { Text(stringResource(label)) },
            singleLine = true,
            keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Next),
        )
    }

    Field(R.string.full_name, form.name, ContentType.PersonFullName) { onChange(form.copy(name = it)) }
    Field(R.string.address_line1, form.line1, ContentType.AddressStreet) { onChange(form.copy(line1 = it)) }
    Field(R.string.address_line2, form.line2, ContentType.AddressAuxiliaryDetails) { onChange(form.copy(line2 = it)) }
    Field(R.string.city, form.city, ContentType.AddressLocality) { onChange(form.copy(city = it)) }
    Field(R.string.state, form.state, ContentType.AddressRegion) { onChange(form.copy(state = it)) }
    Field(R.string.postal_code, form.postalCode, ContentType.PostalCode) { onChange(form.copy(postalCode = it)) }

    fun nameOf(country: String) = Locale.Builder().setRegion(country).build().displayCountry
    if (countries.size > 1) {
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            countries.forEach {
                FilterChip(it == form.country, { onCountry(it) }, label = { Text(nameOf(it)) })
            }
        }
    } else if (form.country.isNotEmpty()) {
        Text(stringResource(R.string.delivers_to, nameOf(form.country)), color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}
