package com.skinet.shop.ui

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Star
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewmodel.CreationExtras
import androidx.lifecycle.viewmodel.compose.viewModel
import coil3.compose.AsyncImage
import com.skinet.shop.AppContainer
import com.skinet.shop.R
import com.skinet.shop.ShopApp
import com.skinet.shop.data.CartTotals
import com.skinet.shop.data.formatCents
import com.skinet.shop.data.formatPercent
import java.time.Instant
import java.time.LocalDateTime
import java.time.OffsetDateTime
import java.time.ZoneId
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.time.format.DateTimeParseException
import java.time.format.FormatStyle

sealed interface Load<out T> {
    data object Loading : Load<Nothing>
    data class Failed(val message: String) : Load<Nothing>
    data class Ready<T>(val value: T) : Load<T>
}

@Composable
inline fun <reified VM : ViewModel> shopViewModel(crossinline create: CreationExtras.(AppContainer) -> VM): VM = viewModel {
    create((this[ViewModelProvider.AndroidViewModelFactory.APPLICATION_KEY] as ShopApp).container)
}

@Composable
fun appContainer(): AppContainer = (LocalContext.current.applicationContext as ShopApp).container

private val Purple = Color(0xFF7D00FA)

@Composable
fun ShopTheme(content: @Composable () -> Unit) {
    val colours = if (isSystemInDarkTheme()) {
        darkColorScheme(
            primary = Color(0xFFD3BBFF), onPrimary = Color(0xFF3F008D),
            secondaryContainer = Color(0xFF4B3D66), onSecondaryContainer = Color(0xFFEBDDFF),
        )
    } else {
        lightColorScheme(
            primary = Purple, onPrimary = Color.White,
            secondaryContainer = Color(0xFFEBDDFF), onSecondaryContainer = Color(0xFF250059),
        )
    }
    MaterialTheme(colorScheme = colours, content = content)
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ShopTopBar(title: String, onBack: (() -> Unit)? = null, actions: @Composable () -> Unit = {}) {
    TopAppBar(
        title = { Text(title, maxLines = 1) },
        navigationIcon = {
            if (onBack != null) {
                IconButton(onClick = onBack) {
                    Icon(Icons.AutoMirrored.Filled.ArrowBack, stringResource(R.string.back))
                }
            }
        },
        actions = { actions() },
    )
}

@Composable
fun <T> LoadContent(state: Load<T>, onRetry: () -> Unit, content: @Composable (T) -> Unit) {
    when (state) {
        Load.Loading -> Centered { CircularProgressIndicator() }
        is Load.Failed -> MessageScreen(state.message, stringResource(R.string.try_again), onRetry)
        is Load.Ready -> content(state.value)
    }
}

@Composable
fun Centered(content: @Composable () -> Unit) {
    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { content() }
}

@Composable
fun MessageScreen(message: String, button: String? = null, onClick: () -> Unit = {}) {
    Centered {
        Column(
            Modifier.padding(32.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            Text(message, textAlign = TextAlign.Center, style = MaterialTheme.typography.bodyLarge)
            if (button != null) Button(onClick = onClick) { Text(button) }
        }
    }
}

@Composable
fun ProductImage(url: String, modifier: Modifier = Modifier, contentScale: ContentScale = ContentScale.Crop) {
    // The product name is always written next to it
    AsyncImage(appContainer().imageUrl(url), contentDescription = null, modifier = modifier, contentScale = contentScale)
}

@Composable
fun Stars(rating: Int, size: Dp = 16.dp) {
    val description = stringResource(R.string.stars, rating)
    Row(Modifier.clearAndSetSemantics { contentDescription = description }) {
        for (star in 1..5) {
            Icon(
                Icons.Default.Star, null, Modifier.size(size),
                tint = if (star <= rating) Color(0xFFF59E0B) else MaterialTheme.colorScheme.outlineVariant,
            )
        }
    }
}

@Composable
fun QuantityStepper(quantity: Int, onChange: (Int) -> Unit, enabled: Boolean = true, min: Int = 1, max: Int = Int.MAX_VALUE) {
    val less = stringResource(R.string.less)
    val more = stringResource(R.string.more)
    Row(verticalAlignment = Alignment.CenterVertically) {
        IconButton(onClick = { onChange(-1) }, enabled = enabled && quantity > min) {
            Text("−", Modifier.clearAndSetSemantics { contentDescription = less }, style = MaterialTheme.typography.titleLarge)
        }
        Text("$quantity", style = MaterialTheme.typography.titleMedium)
        IconButton(onClick = { onChange(1) }, enabled = enabled && quantity < max) {
            Text("+", Modifier.clearAndSetSemantics { contentDescription = more }, style = MaterialTheme.typography.titleLarge)
        }
    }
}

@Composable
fun PriceRow(label: String, cents: Long, bold: Boolean = false) {
    val weight = if (bold) FontWeight.Bold else null
    Row(Modifier.fillMaxWidth().padding(vertical = 4.dp), Arrangement.SpaceBetween) {
        Text(label, fontWeight = weight)
        Text(formatCents(cents), fontWeight = weight)
    }
}

@Composable
fun taxLabel(name: String, percent: Double, included: Boolean): String =
    stringResource(if (included) R.string.tax_included else R.string.tax_added, name, formatPercent(percent))

@Composable
fun OrderSummary(totals: CartTotals) {
    Column {
        PriceRow(stringResource(R.string.subtotal), totals.subtotal)
        if (totals.discount > 0) PriceRow(stringResource(R.string.discount), -totals.discount)
        PriceRow(stringResource(R.string.delivery_fee), totals.shipping)
        totals.countryTax?.let { PriceRow(taxLabel(it.name, it.ratePercent, it.pricesIncludeTax), totals.tax) }
        HorizontalDivider(Modifier.padding(vertical = 8.dp))
        PriceRow(stringResource(R.string.total), totals.total, bold = true)
    }
}

private val dateFormat = DateTimeFormatter.ofLocalizedDate(FormatStyle.MEDIUM)
private val dateTimeFormat = DateTimeFormatter.ofLocalizedDateTime(FormatStyle.MEDIUM, FormatStyle.SHORT)

/** The server sends UTC, sometimes without saying so. */
fun formatDate(date: String) = format(date, dateFormat)

fun formatDateTime(date: String) = format(date, dateTimeFormat)

private fun format(date: String, format: DateTimeFormatter): String = try {
    parseUtc(date).atZone(ZoneId.systemDefault()).format(format)
} catch (_: DateTimeParseException) {
    date
}

fun parseUtc(date: String): Instant = try {
    OffsetDateTime.parse(date).toInstant()
} catch (_: DateTimeParseException) {
    LocalDateTime.parse(date).toInstant(ZoneOffset.UTC)
}
