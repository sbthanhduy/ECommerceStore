package com.skinet.shop.ui

import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.Home
import androidx.compose.material.icons.filled.Person
import androidx.compose.material.icons.filled.ShoppingCart
import androidx.compose.material3.Badge
import androidx.compose.material3.BadgedBox
import androidx.compose.material3.Icon
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.NavDestination.Companion.hasRoute
import androidx.navigation.NavGraph.Companion.findStartDestination
import androidx.navigation.NavHostController
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.currentBackStackEntryAsState
import androidx.navigation.compose.rememberNavController
import androidx.navigation.toRoute
import com.skinet.shop.R
import kotlinx.serialization.Serializable

@Serializable object ShopRoute
@Serializable object WishlistRoute
@Serializable object CartRoute
@Serializable object AccountRoute
@Serializable data class ProductRoute(val id: Int)
@Serializable object CheckoutRoute
@Serializable object OrdersRoute
@Serializable data class OrderRoute(val id: Int, val justPaid: Boolean = false)
@Serializable data class LoginRoute(val toCheckout: Boolean = false)
@Serializable data class RegisterRoute(val toCheckout: Boolean = false)
@Serializable object ForgotPasswordRoute
@Serializable object ChangePasswordRoute

private class Tab(val route: Any, val label: Int, val icon: ImageVector)

private val tabs = listOf(
    Tab(ShopRoute, R.string.shop, Icons.Default.Home),
    Tab(WishlistRoute, R.string.wishlist, Icons.Default.Favorite),
    Tab(CartRoute, R.string.cart, Icons.Default.ShoppingCart),
    Tab(AccountRoute, R.string.account, Icons.Default.Person),
)

@Composable
fun ShopNavigation() {
    val container = appContainer()
    val nav = rememberNavController()
    val snackbar = remember { SnackbarHostState() }

    LaunchedEffect(Unit) { container.messages.collect { snackbar.showSnackbar(it) } }
    LaunchedEffect(Unit) { container.tryOrShow { container.cart.load() } }

    Scaffold(
        bottomBar = { ShopBottomBar(nav) },
        snackbarHost = { SnackbarHost(snackbar) },
        contentWindowInsets = WindowInsets.navigationBars,
    ) { padding ->
        ShopNavHost(nav, Modifier.padding(padding).consumeWindowInsets(padding).imePadding())
    }
}

@Composable
private fun ShopBottomBar(nav: NavHostController) {
    val entry by nav.currentBackStackEntryAsState()
    val destination = entry?.destination ?: return
    val selected = tabs.find { destination.hasRoute(it.route::class) } ?: return

    val cart by appContainer().cart.cart.collectAsStateWithLifecycle()
    val itemCount = cart?.items?.sumOf { it.quantity } ?: 0

    NavigationBar {
        tabs.forEach { tab ->
            NavigationBarItem(
                selected = tab === selected,
                onClick = { nav.openTab(tab.route) },
                label = { Text(stringResource(tab.label)) },
                icon = {
                    BadgedBox(badge = { if (tab.route == CartRoute && itemCount > 0) Badge { Text("$itemCount") } }) {
                        Icon(tab.icon, contentDescription = null)
                    }
                },
            )
        }
    }
}

private fun NavHostController.openTab(route: Any) = navigate(route) {
    popUpTo(graph.findStartDestination().id) { saveState = true }
    launchSingleTop = true
    restoreState = true
}

@Composable
private fun ShopNavHost(nav: NavHostController, modifier: Modifier) {
    val back: () -> Unit = { nav.popBackStack() }
    val openProduct: (Int) -> Unit = { nav.navigate(ProductRoute(it)) }
    val openLogin: () -> Unit = { nav.navigate(LoginRoute()) }

    // Leaves login and registration behind, so "back" doesn't return to them
    fun afterLogin(toCheckout: Boolean) {
        nav.popBackStack<LoginRoute>(inclusive = true)
        if (toCheckout) nav.navigate(CheckoutRoute)
    }

    NavHost(nav, startDestination = ShopRoute, modifier = modifier) {
        composable<ShopRoute> { ShopScreen(openProduct, openLogin) }
        composable<ProductRoute> { ProductScreen(it.toRoute<ProductRoute>().id, back, openLogin, openCart = { nav.openTab(CartRoute) }) }
        composable<WishlistRoute> { WishlistScreen(openProduct, openLogin) }
        composable<CartRoute> {
            CartScreen(
                openProduct = openProduct,
                openShop = { nav.openTab(ShopRoute) },
                openCheckout = { loggedIn -> nav.navigate(if (loggedIn) CheckoutRoute else LoginRoute(toCheckout = true)) },
            )
        }
        composable<CheckoutRoute> {
            CheckoutScreen(back, onPaid = { orderId ->
                nav.navigate(OrderRoute(orderId, justPaid = true)) { popUpTo<CheckoutRoute> { inclusive = true } }
            })
        }
        composable<AccountRoute> {
            AccountScreen(
                openLogin = openLogin,
                openRegister = {
                    nav.navigate(LoginRoute())
                    nav.navigate(RegisterRoute())
                },
                openOrders = { nav.navigate(OrdersRoute) },
                openChangePassword = { nav.navigate(ChangePasswordRoute) },
            )
        }
        composable<OrdersRoute> { OrdersScreen(back, openOrder = { nav.navigate(OrderRoute(it)) }) }
        composable<OrderRoute> {
            val route = it.toRoute<OrderRoute>()
            OrderScreen(route.id, route.justPaid, back)
        }
        composable<LoginRoute> {
            val toCheckout = it.toRoute<LoginRoute>().toCheckout
            LoginScreen(
                onBack = back,
                onDone = { afterLogin(toCheckout) },
                openRegister = { nav.navigate(RegisterRoute(toCheckout)) },
                openForgotPassword = { nav.navigate(ForgotPasswordRoute) },
            )
        }
        composable<RegisterRoute> {
            val toCheckout = it.toRoute<RegisterRoute>().toCheckout
            RegisterScreen(back, onDone = { afterLogin(toCheckout) })
        }
        composable<ForgotPasswordRoute> { ForgotPasswordScreen(back) }
        composable<ChangePasswordRoute> { ChangePasswordScreen(back) }
    }
}
