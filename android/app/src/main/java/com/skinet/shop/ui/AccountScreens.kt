package com.skinet.shop.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.ListItem
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.autofill.ContentType
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentType
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.skinet.shop.AppContainer
import com.skinet.shop.R
import com.skinet.shop.data.ChangePassword
import com.skinet.shop.data.ForgotPassword
import com.skinet.shop.data.Registration
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.launch
import retrofit2.HttpException

@Composable
fun AccountScreen(openLogin: () -> Unit, openRegister: () -> Unit, openOrders: () -> Unit, openChangePassword: () -> Unit) {
    val container = appContainer()
    val loggedIn by container.account.loggedIn.collectAsStateWithLifecycle()
    val user by container.account.user.collectAsStateWithLifecycle()

    Column {
        ShopTopBar(stringResource(R.string.account))
        Column(
            Modifier.verticalScroll(rememberScrollState()).padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            if (!loggedIn) {
                Text(stringResource(R.string.account_intro))
                Button(onClick = openLogin, Modifier.fillMaxWidth()) { Text(stringResource(R.string.log_in)) }
                OutlinedButton(onClick = openRegister, Modifier.fillMaxWidth()) { Text(stringResource(R.string.register)) }
                return@Column
            }

            user?.let {
                Text(it.fullName, style = MaterialTheme.typography.headlineSmall)
                Text(it.email)
                if (!it.emailConfirmed) ConfirmEmailCard()
            }
            Column {
                AccountLink(R.string.orders, openOrders)
                AccountLink(R.string.change_password, openChangePassword)
                AccountLink(R.string.log_out) { container.account.logout() }
            }
        }
    }
}

@Composable
private fun AccountLink(label: Int, onClick: () -> Unit) {
    ListItem(headlineContent = { Text(stringResource(label)) }, modifier = Modifier.clickable(onClick = onClick))
    HorizontalDivider()
}

@Composable
private fun ConfirmEmailCard() {
    val form = rememberForm()
    val sent = stringResource(R.string.confirmation_sent)
    Card {
        Column(Modifier.padding(16.dp)) {
            Text(stringResource(R.string.confirm_email))
            TextButton(
                onClick = { form.submit { container.api.resendConfirmation(); container.show(sent) } },
                enabled = !form.busy,
            ) { Text(stringResource(R.string.send_again)) }
        }
    }
}

@Composable
fun LoginScreen(onBack: () -> Unit, onDone: () -> Unit, openRegister: () -> Unit, openForgotPassword: () -> Unit) {
    val form = rememberForm()
    var email by rememberSaveable { mutableStateOf("") }
    var password by remember { mutableStateOf("") }
    val wrongPassword = stringResource(R.string.wrong_password)

    FormScreen(stringResource(R.string.log_in), onBack) {
        TextInput(R.string.email, email, ContentType.Username, KeyboardType.Email) { email = it }
        TextInput(R.string.password, password, ContentType.Password, KeyboardType.Password) { password = it }
        SubmitButton(R.string.log_in, form.busy || email.isBlank() || password.isEmpty()) {
            form.submit {
                try {
                    container.account.login(email.trim(), password)
                    onDone()
                } catch (e: HttpException) {
                    if (e.code() != 401) throw e
                    container.show(wrongPassword)
                }
            }
        }
        TextButton(onClick = openForgotPassword, Modifier.fillMaxWidth()) { Text(stringResource(R.string.forgot_password)) }
        TextButton(onClick = openRegister, Modifier.fillMaxWidth()) { Text(stringResource(R.string.new_here)) }
    }
}

@Composable
fun RegisterScreen(onBack: () -> Unit, onDone: () -> Unit) {
    val form = rememberForm()
    var firstName by rememberSaveable { mutableStateOf("") }
    var lastName by rememberSaveable { mutableStateOf("") }
    var email by rememberSaveable { mutableStateOf("") }
    var password by remember { mutableStateOf("") }

    FormScreen(stringResource(R.string.register), onBack) {
        TextInput(R.string.first_name, firstName, ContentType.PersonFirstName) { firstName = it }
        TextInput(R.string.last_name, lastName, ContentType.PersonLastName) { lastName = it }
        TextInput(R.string.email, email, ContentType.NewUsername, KeyboardType.Email) { email = it }
        TextInput(R.string.password, password, ContentType.NewPassword, KeyboardType.Password) { password = it }
        Text(stringResource(R.string.password_rules), style = MaterialTheme.typography.bodySmall)
        SubmitButton(R.string.register, form.busy || listOf(firstName, lastName, email, password).any { it.isBlank() }) {
            form.submit {
                container.account.register(Registration(firstName.trim(), lastName.trim(), email.trim(), password))
                onDone()
            }
        }
    }
}

@Composable
fun ForgotPasswordScreen(onBack: () -> Unit) {
    val form = rememberForm()
    var email by rememberSaveable { mutableStateOf("") }
    val sent = stringResource(R.string.reset_sent)

    FormScreen(stringResource(R.string.reset_password), onBack) {
        Text(stringResource(R.string.reset_intro))
        TextInput(R.string.email, email, ContentType.Username, KeyboardType.Email) { email = it }
        SubmitButton(R.string.send_link, form.busy || email.isBlank()) {
            form.submit {
                container.api.forgotPassword(ForgotPassword(email.trim()))
                container.show(sent)
                onBack()
            }
        }
    }
}

@Composable
fun ChangePasswordScreen(onBack: () -> Unit) {
    val form = rememberForm()
    var current by remember { mutableStateOf("") }
    var new by remember { mutableStateOf("") }
    val changed = stringResource(R.string.password_changed)
    val failed = stringResource(R.string.password_not_changed)

    FormScreen(stringResource(R.string.change_password), onBack) {
        TextInput(R.string.current_password, current, ContentType.Password, KeyboardType.Password) { current = it }
        TextInput(R.string.new_password, new, ContentType.NewPassword, KeyboardType.Password) { new = it }
        Text(stringResource(R.string.password_rules), style = MaterialTheme.typography.bodySmall)
        SubmitButton(R.string.save, form.busy || current.isEmpty() || new.isEmpty()) {
            form.submit {
                try {
                    container.api.changePassword(ChangePassword(current, new))
                } catch (e: HttpException) {
                    if (e.code() != 400) throw e
                    container.show(failed)
                    return@submit
                }
                // A new password ends every login that was made with the old one, also this one
                container.account.user.value?.let { container.account.login(it.email, new) }
                container.show(changed)
                onBack()
            }
        }
    }
}

/** Runs one action at a time and shows its error. */
private class Form(val container: AppContainer, private val scope: CoroutineScope) {
    var busy by mutableStateOf(false)
        private set

    fun submit(action: suspend Form.() -> Unit) {
        if (busy) return
        scope.launch {
            busy = true
            container.tryOrShow { action() }
            busy = false
        }
    }
}

@Composable
private fun rememberForm(): Form {
    val container = appContainer()
    val scope = rememberCoroutineScope()
    return remember { Form(container, scope) }
}

@Composable
private fun FormScreen(title: String, onBack: () -> Unit, content: @Composable () -> Unit) {
    Column {
        ShopTopBar(title, onBack)
        Column(
            Modifier.verticalScroll(rememberScrollState()).padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) { content() }
    }
}

@Composable
private fun SubmitButton(label: Int, disabled: Boolean, onClick: () -> Unit) {
    Button(onClick, Modifier.fillMaxWidth(), enabled = !disabled) { Text(stringResource(label)) }
}

@Composable
private fun TextInput(
    label: Int, value: String, type: ContentType, keyboard: KeyboardType = KeyboardType.Text, onChange: (String) -> Unit,
) {
    val isName = keyboard == KeyboardType.Text
    OutlinedTextField(
        value, onChange, Modifier.fillMaxWidth().semantics { contentType = type },
        label = { Text(stringResource(label)) },
        singleLine = true,
        visualTransformation = if (keyboard == KeyboardType.Password) PasswordVisualTransformation() else VisualTransformation.None,
        keyboardOptions = KeyboardOptions(
            capitalization = if (isName) KeyboardCapitalization.Words else KeyboardCapitalization.None,
            keyboardType = keyboard,
            imeAction = ImeAction.Next,
        ),
    )
}
