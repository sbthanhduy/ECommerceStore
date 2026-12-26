package com.skinet.shop.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.ShoppingCart
import androidx.compose.material.icons.filled.Star
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.lifecycle.ViewModel
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewModelScope
import com.skinet.shop.AppContainer
import com.skinet.shop.R
import com.skinet.shop.data.Product
import com.skinet.shop.data.ProductReviews
import com.skinet.shop.data.Review
import com.skinet.shop.data.SaveReview
import com.skinet.shop.data.colours
import com.skinet.shop.data.findVariant
import com.skinet.shop.data.formatPrice
import com.skinet.shop.data.sizes
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch
import kotlin.math.roundToInt

class ProductViewModel(private val container: AppContainer, private val productId: Int) : ViewModel() {
    var product by mutableStateOf<Load<Product>>(Load.Loading)
        private set
    var reviews by mutableStateOf<ProductReviews?>(null)
        private set
    var size by mutableStateOf<String?>(null)
    var colour by mutableStateOf<String?>(null)
    var quantity by mutableIntStateOf(1)
    var busy by mutableStateOf(false)
        private set

    private var reviewPages = 1

    fun load() {
        viewModelScope.launch { loadReviews() }
        viewModelScope.launch {
            // Refreshes in the background when the product is already on the screen
            if (product is Load.Failed) product = Load.Loading
            product = try {
                val loaded = container.api.product(productId)
                size = size ?: loaded.sizes.singleOrNull()
                colour = colour ?: loaded.colours.singleOrNull()
                Load.Ready(loaded)
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                product as? Load.Ready ?: Load.Failed(container.errors.of(e))
            }
        }
    }

    fun addToCart(product: Product, message: String) = run {
        container.cart.add(product, product.findVariant(size, colour), quantity)
        quantity = 1
        container.show(message)
    }

    fun loadMoreReviews() = run {
        val current = reviews ?: return@run
        val next = container.api.reviews(productId, reviewPages + 1, PAGE_SIZE)
        reviewPages++
        reviews = next.copy(reviews = (current.reviews + next.reviews).distinctBy { it.id })
    }

    fun saveReview(rating: Int, comment: String, onSaved: () -> Unit) = run {
        container.api.saveReview(productId, SaveReview(rating, comment.trim()))
        loadReviews()
        onSaved()
    }

    fun deleteReview(review: Review) = run {
        container.api.deleteReview(productId, review.id)
        loadReviews()
    }

    private suspend fun loadReviews() {
        container.tryOrShow {
            reviews = container.api.reviews(productId, 1, PAGE_SIZE)
            reviewPages = 1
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
        const val PAGE_SIZE = 10
    }
}

@Composable
fun ProductScreen(id: Int, onBack: () -> Unit, openLogin: () -> Unit, openCart: () -> Unit) {
    val model = shopViewModel { ProductViewModel(it, id) }
    val state = model.product
    // Also when coming back: the stock may have changed, and who bought the product can now review it
    LifecycleResumeEffect(Unit) {
        model.load()
        onPauseOrDispose { }
    }

    Column {
        ShopTopBar("", onBack) {
            if (state is Load.Ready) WishlistButton(state.value, openLogin)
            IconButton(onClick = openCart) { Icon(Icons.Default.ShoppingCart, stringResource(R.string.cart)) }
        }
        LoadContent(state, model::load) { product ->
            Column(Modifier.verticalScroll(rememberScrollState())) {
                ProductImage(product.pictureUrl, Modifier.fillMaxWidth().heightIn(max = 360.dp), ContentScale.Fit)
                Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    ProductOptions(model, product)
                    HorizontalDivider()
                    Text(product.description)
                    HorizontalDivider()
                    Reviews(model)
                }
            }
        }
    }
}

@Composable
private fun ProductOptions(model: ProductViewModel, product: Product) {
    val cart by appContainer().cart.cart.collectAsStateWithLifecycle()

    val variant = product.findVariant(model.size, model.colour)
    val mustChoose = product.variants.isNotEmpty() && variant == null
    val choiceMissing = (product.sizes.isNotEmpty() && model.size == null) ||
        (product.colours.isNotEmpty() && model.colour == null)
    val stock = variant?.quantityInStock ?: product.quantityInStock
    val inCart = cart?.items?.find { it.isSame(product.id, variant?.id) }?.quantity ?: 0
    val available = if (mustChoose) 0 else minOf(stock, product.saleLimit ?: stock) - inCart

    Text("${product.brand} · ${product.type}", color = MaterialTheme.colorScheme.onSurfaceVariant)
    Text(product.name, style = MaterialTheme.typography.headlineSmall)
    Text(
        variant?.let { formatPrice(it.currentPrice) } ?: productPrice(product),
        style = MaterialTheme.typography.headlineMedium,
        fontWeight = FontWeight.Bold,
    )
    RegularPrice(variant?.price ?: product.price, variant?.currentPrice ?: product.currentPrice)
    if (product.saleEndsAt != null) {
        Text(stringResource(R.string.sale_ends, formatDateTime(product.saleEndsAt)), color = MaterialTheme.colorScheme.error)
    }
    product.saleLimit?.let { Text(stringResource(R.string.sale_limit, it)) }

    Options(stringResource(R.string.size), product.sizes, model.size) { model.size = it; model.quantity = 1 }
    Options(stringResource(R.string.colour), product.colours, model.colour) { model.colour = it; model.quantity = 1 }

    when {
        mustChoose && choiceMissing -> Text(stringResource(R.string.choose_options))
        mustChoose -> Text(stringResource(R.string.not_available), color = MaterialTheme.colorScheme.error)
        stock < 1 -> Text(stringResource(R.string.out_of_stock), color = MaterialTheme.colorScheme.error)
        stock <= 5 -> Text(stringResource(R.string.only_left, stock), color = MaterialTheme.colorScheme.error)
        else -> Text(stringResource(R.string.in_stock))
    }
    if (inCart > 0) Text(stringResource(R.string.in_cart, inCart))

    val added = stringResource(R.string.added_to_cart, product.name)
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        QuantityStepper(model.quantity, { model.quantity += it }, enabled = available > 0, max = available)
        Button(
            onClick = { model.addToCart(product, added) },
            enabled = !model.busy && model.quantity <= available,
            modifier = Modifier.weight(1f),
        ) { Text(stringResource(R.string.add_to_cart)) }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Options(title: String, options: List<String>, selected: String?, onSelect: (String) -> Unit) {
    if (options.isEmpty()) return
    Column {
        Text(title, style = MaterialTheme.typography.titleSmall)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            options.forEach {
                FilterChip(selected = it == selected, onClick = { onSelect(it) }, label = { Text(it) })
            }
        }
    }
}

@Composable
private fun Reviews(model: ProductViewModel) {
    val reviews = model.reviews ?: return
    var writing by rememberSaveable { mutableStateOf(false) }

    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Text(stringResource(R.string.reviews), style = MaterialTheme.typography.titleLarge)
        if (reviews.count > 0) {
            Stars(reviews.averageRating.roundToInt())
            Text(stringResource(R.string.rating_summary, reviews.averageRating, reviews.count))
        }
    }
    if (reviews.count == 0) Text(stringResource(R.string.no_reviews))
    if (reviews.canReview) {
        OutlinedButton(onClick = { writing = true }) { Text(stringResource(R.string.write_review)) }
    }

    reviews.reviews.forEach { review ->
        Column {
            Stars(review.rating)
            Text("${review.authorName} · ${formatDate(review.createdAt)}", color = MaterialTheme.colorScheme.onSurfaceVariant)
            Text(review.comment)
            if (review.isMine) {
                TextButton(onClick = { model.deleteReview(review) }, enabled = !model.busy) { Text(stringResource(R.string.delete)) }
            }
        }
    }
    if (reviews.reviews.size < reviews.count) {
        TextButton(onClick = model::loadMoreReviews, enabled = !model.busy) { Text(stringResource(R.string.more_reviews)) }
    }

    if (writing) {
        ReviewDialog(
            mine = reviews.reviews.find { it.isMine },
            busy = model.busy,
            onSave = { rating, comment -> model.saveReview(rating, comment) { writing = false } },
            onDismiss = { writing = false },
        )
    }
}

@Composable
private fun ReviewDialog(mine: Review?, busy: Boolean, onSave: (Int, String) -> Unit, onDismiss: () -> Unit) {
    var rating by rememberSaveable { mutableIntStateOf(mine?.rating ?: 0) }
    var comment by rememberSaveable { mutableStateOf(mine?.comment.orEmpty()) }

    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(stringResource(R.string.write_review)) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Row {
                    for (star in 1..5) {
                        IconButton(onClick = { rating = star }) {
                            Icon(
                                Icons.Default.Star, stringResource(R.string.stars, star),
                                tint = if (star <= rating) Color(0xFFF59E0B) else MaterialTheme.colorScheme.outlineVariant,
                            )
                        }
                    }
                }
                OutlinedTextField(
                    value = comment,
                    onValueChange = { comment = it.take(2000) },
                    label = { Text(stringResource(R.string.your_review)) },
                    minLines = 3,
                )
            }
        },
        confirmButton = {
            Button(onClick = { onSave(rating, comment) }, enabled = !busy && rating > 0 && comment.isNotBlank()) {
                Text(stringResource(R.string.save))
            }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text(stringResource(R.string.cancel)) } },
    )
}
