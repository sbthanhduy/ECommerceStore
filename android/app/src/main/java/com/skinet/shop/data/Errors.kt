package com.skinet.shop.data

import android.content.Context
import com.skinet.shop.R
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull
import retrofit2.HttpException
import java.io.IOException

/** Turns any error into a text for the customer. */
class ErrorTexts(private val context: Context) {
    fun of(error: Throwable): String = when (error) {
        is HttpException -> when (error.code()) {
            401 -> context.getString(R.string.error_login_again)
            404 -> context.getString(R.string.error_not_found)
            429 -> context.getString(R.string.error_too_many_requests)
            in 500..599 -> context.getString(R.string.error_server)
            else -> serverMessage(error.response()?.errorBody()?.string().orEmpty())
                ?: context.getString(R.string.error_unknown)
        }
        is IOException -> context.getString(R.string.error_connection)
        else -> context.getString(R.string.error_unknown)
    }
}

/** The API answers with plain text, with {message}, or with {title, errors} for invalid input. */
fun serverMessage(body: String): String? {
    val json = try {
        ShopApi.json.parseToJsonElement(body)
    } catch (_: SerializationException) {
        return body.trim().takeIf { it.isNotEmpty() && !it.startsWith("<") }
    }

    return when (json) {
        is JsonPrimitive -> json.contentOrNull
        is JsonObject -> validationErrors(json["errors"]) ?: json.text("message") ?: json.text("title")
        else -> null
    }?.takeIf { it.isNotBlank() }
}

private fun validationErrors(errors: JsonElement?): String? = (errors as? JsonObject)?.values
    ?.flatMap { it as? JsonArray ?: emptyList() }
    ?.mapNotNull { (it as? JsonPrimitive)?.contentOrNull }
    ?.joinToString("\n")
    ?.takeIf { it.isNotEmpty() }

private fun JsonObject.text(key: String) = (this[key] as? JsonPrimitive)?.contentOrNull
