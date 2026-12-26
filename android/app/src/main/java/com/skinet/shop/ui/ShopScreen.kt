package com.skinet.shop.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.grid.rememberLazyGridState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.FavoriteBorder
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.ViewModel
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewModelScope
import com.skinet.shop.AppContainer
import com.skinet.shop.R
import com.skinet.shop.data.Product
import com.skinet.shop.data.formatPrice
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

data class ProductFilter(
    val search: String = "",
    val brands: Set<String> = emptySet(),
    val types: Set<String> = emptySet(),
    val sort: String = "name",
) {
    val count get() = brands.size + types.size
}

class ShopViewModel(private val container: AppContainer) : ViewModel() {
    var filter by mutableStateOf(ProductFilter())
        private set
    var products by mutableStateOf<List<Product>>(emptyList())
        private set
    var count by mutableIntStateOf(0)
        private set
    var loading by mutableStateOf(true)
        private set
    var error by mutableStateOf<String?>(null)
        private set
    var brands by mutableStateOf<List<String>>(emptyList())
        private set
    var types by mutableStateOf<List<String>>(emptyList())
        private set

    private var page = 1
    private var job: Job? = null

    init {
        reload()
    }

    fun changeFilter(new: ProductFilter) {
        // Don't search for every single letter
        val wait = if (new.search != filter.search) 400L else 0
        filter = new
        reload(wait)
    }

    fun reload(wait: Long = 0) {
        job?.cancel()
        job = viewModelScope.launch {
            delay(wait)
            load(1)
        }
    }

    fun loadMore() {
        if (loading || error != null || products.size >= count) return
        job = viewModelScope.launch { load(page + 1) }
    }

    fun loadFilters() {
        if (brands.isNotEmpty() && types.isNotEmpty()) return
        viewModelScope.launch {
            container.tryOrShow {
                brands = container.api.brands()
                types = container.api.types()
            }
        }
    }

    private suspend fun load(number: Int) {
        loading = true
        error = null
        try {
            val result = container.api.products(
                search = filter.search.trim().ifEmpty { null },
                brands = filter.brands.joinToString(",").ifEmpty { null },
                types = filter.types.joinToString(",").ifEmpty { null },
                sort = filter.sort,
                page = number,
                pageSize = 20,
            )
            // A product can move to the next page while the customer is scrolling
            products = if (number == 1) result.data else (products + result.data).distinctBy { it.id }
            count = if (result.data.isEmpty()) products.size else result.count
            page = number
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            error = container.errors.of(e)
            // The old products don't match the new filter
            if (number == 1) products = emptyList()
        }
        loading = false
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ShopScreen(openProduct: (Int) -> Unit, openLogin: () -> Unit) {
    val model = shopViewModel { ShopViewModel(it) }
    var showFilters by remember { mutableStateOf(false) }
    val grid = rememberLazyGridState()

    LaunchedEffect(grid) {
        snapshotFlow { (grid.layoutInfo.visibleItemsInfo.lastOrNull()?.index ?: 0) >= model.products.size - 4 && !model.loading }
            .collect { nearEnd -> if (nearEnd) model.loadMore() }
    }

    // Otherwise the list stays at the product that was on top before
    var shownFilter by remember { mutableStateOf(model.filter) }
    LaunchedEffect(model.products) {
        if (shownFilter != model.filter) {
            shownFilter = model.filter
            grid.scrollToItem(0)
        }
    }

    Column {
        ShopTopBar(stringResource(R.string.app_name))
        OutlinedTextField(
            value = model.filter.search,
            onValueChange = { model.changeFilter(model.filter.copy(search = it)) },
            modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp),
            placeholder = { Text(stringResource(R.string.search_products)) },
            leadingIcon = { Icon(Icons.Default.Search, null) },
            trailingIcon = {
                if (model.filter.search.isNotEmpty()) {
                    IconButton(onClick = { model.changeFilter(model.filter.copy(search = "")) }) {
                        Icon(Icons.Default.Close, stringResource(R.string.clear_search))
                    }
                }
            },
            singleLine = true,
        )
        TextButton(onClick = { model.loadFilters(); showFilters = true }, Modifier.padding(horizontal = 8.dp)) {
            val active = model.filter.count
            Text(if (active == 0) stringResource(R.string.filter_and_sort) else stringResource(R.string.filter_and_sort_active, active))
        }

        PullToRefreshBox(
            isRefreshing = model.loading && model.products.isNotEmpty(),
            onRefresh = { model.reload() },
            modifier = Modifier.weight(1f),
        ) {
            val error = model.error
            when {
                error != null && model.products.isEmpty() ->
                    MessageScreen(error, stringResource(R.string.try_again)) { model.reload() }
                model.loading && model.products.isEmpty() -> Centered { CircularProgressIndicator() }
                model.products.isEmpty() -> MessageScreen(stringResource(R.string.no_products))
                else -> LazyVerticalGrid(
                    columns = GridCells.Adaptive(160.dp),
                    state = grid,
                    contentPadding = PaddingValues(16.dp),
                    horizontalArrangement = Arrangement.spacedBy(12.dp),
                    verticalArrangement = Arrangement.spacedBy(12.dp),
                ) {
                    items(model.products, key = { it.id }) { ProductCard(it, { openProduct(it.id) }, openLogin) }
                    if (error != null) {
                        item(span = { GridItemSpan(maxLineSpan) }) {
                            TextButton(onClick = { model.reload() }) { Text("$error ${stringResource(R.string.try_again)}") }
                        }
                    }
                }
            }
        }
    }

    if (showFilters) {
        ModalBottomSheet(onDismissRequest = { showFilters = false }) {
            FilterSheet(model) { showFilters = false }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun FilterSheet(model: ShopViewModel, onClose: () -> Unit) {
    val filter = model.filter

    @Composable
    fun Choices(title: String, options: List<String>, selected: Set<String>, onChange: (Set<String>) -> Unit) {
        Text(title, style = MaterialTheme.typography.titleMedium)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            options.forEach { option ->
                FilterChip(
                    selected = option in selected,
                    onClick = { onChange(if (option in selected) selected - option else selected + option) },
                    label = { Text(option) },
                )
            }
        }
    }

    Column(
        Modifier.verticalScroll(rememberScrollState()).padding(horizontal = 24.dp).padding(bottom = 24.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Text(stringResource(R.string.sort_by), style = MaterialTheme.typography.titleMedium)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            listOf(
                "name" to R.string.sort_name,
                "priceAsc" to R.string.sort_price_low,
                "priceDesc" to R.string.sort_price_high,
            ).forEach { (sort, label) ->
                FilterChip(
                    selected = filter.sort == sort,
                    onClick = { model.changeFilter(filter.copy(sort = sort)) },
                    label = { Text(stringResource(label)) },
                )
            }
        }
        Choices(stringResource(R.string.brands), model.brands, filter.brands) { model.changeFilter(filter.copy(brands = it)) }
        Choices(stringResource(R.string.types), model.types, filter.types) { model.changeFilter(filter.copy(types = it)) }

        Button(onClick = onClose, Modifier.fillMaxWidth()) {
            Text(
                if (model.loading) stringResource(R.string.show_products)
                else pluralStringResource(R.plurals.show_product_count, model.count, model.count)
            )
        }
        if (filter.count > 0) {
            TextButton(
                onClick = { model.changeFilter(filter.copy(brands = emptySet(), types = emptySet())) },
                Modifier.fillMaxWidth(),
            ) { Text(stringResource(R.string.clear_filters)) }
        }
    }
}

@Composable
fun ProductCard(product: Product, onClick: () -> Unit, openLogin: () -> Unit) {
    Card(Modifier.clickable(onClick = onClick)) {
        Box {
            ProductImage(product.pictureUrl, Modifier.fillMaxWidth().aspectRatio(1f))
            WishlistButton(product, openLogin, Modifier.align(Alignment.TopEnd))
        }
        Column(Modifier.padding(12.dp)) {
            Text(product.name, minLines = 2, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Text(productPrice(product), style = MaterialTheme.typography.titleMedium)
            RegularPrice(product.price, product.currentPrice)
            if (product.quantityInStock < 1) {
                Text(stringResource(R.string.out_of_stock), color = MaterialTheme.colorScheme.error)
            }
        }
    }
}

@Composable
fun productPrice(product: Product): String {
    val price = formatPrice(product.currentPrice)
    return if (product.variants.distinctBy { it.currentPrice }.size > 1) stringResource(R.string.price_from, price) else price
}

/** Crossed out, only shown when the product is cheaper now. */
@Composable
fun RegularPrice(price: Double, currentPrice: Double) {
    if (currentPrice >= price) return
    val description = stringResource(R.string.regular_price, formatPrice(price))
    Text(
        formatPrice(price),
        Modifier.semantics { contentDescription = description },
        color = MaterialTheme.colorScheme.onSurfaceVariant,
        textDecoration = TextDecoration.LineThrough,
    )
}

@Composable
fun WishlistButton(product: Product, openLogin: () -> Unit, modifier: Modifier = Modifier) {
    val container = appContainer()
    val loggedIn by container.account.loggedIn.collectAsStateWithLifecycle()
    val wishlist by container.wishlist.products.collectAsStateWithLifecycle()
    val onList = wishlist.orEmpty().any { it.id == product.id }
    val scope = rememberCoroutineScope()
    var busy by remember { mutableStateOf(false) }

    IconButton(
        onClick = {
            if (!loggedIn) return@IconButton openLogin()
            scope.launch {
                busy = true
                container.tryOrShow { container.wishlist.toggle(product) }
                busy = false
            }
        },
        enabled = !busy,
        modifier = modifier,
    ) {
        Icon(
            if (onList) Icons.Default.Favorite else Icons.Default.FavoriteBorder,
            stringResource(if (onList) R.string.remove_from_wishlist else R.string.add_to_wishlist),
            tint = MaterialTheme.colorScheme.error,
        )
    }
}

@Composable
fun WishlistScreen(openProduct: (Int) -> Unit, openLogin: () -> Unit) {
    val container = appContainer()
    val loggedIn by container.account.loggedIn.collectAsStateWithLifecycle()
    val products by container.wishlist.products.collectAsStateWithLifecycle()
    val scope = rememberCoroutineScope()
    var failed by remember { mutableStateOf(false) }

    suspend fun load() {
        failed = !container.tryOrShow { container.wishlist.load() }
    }
    // Prices and stock may have changed since the last visit
    LaunchedEffect(loggedIn) { if (loggedIn) load() }

    Column {
        ShopTopBar(stringResource(R.string.wishlist))
        val list = products
        when {
            !loggedIn -> MessageScreen(stringResource(R.string.wishlist_login), stringResource(R.string.log_in), openLogin)
            list == null && failed ->
                MessageScreen(stringResource(R.string.error_unknown), stringResource(R.string.try_again)) { scope.launch { load() } }
            list == null -> Centered { CircularProgressIndicator() }
            list.isEmpty() -> MessageScreen(stringResource(R.string.wishlist_empty))
            else -> LazyVerticalGrid(
                columns = GridCells.Adaptive(160.dp),
                contentPadding = PaddingValues(16.dp),
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                items(list, key = { it.id }) { ProductCard(it, { openProduct(it.id) }, openLogin) }
            }
        }
    }
}
