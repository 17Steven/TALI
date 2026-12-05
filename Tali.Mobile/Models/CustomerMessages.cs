namespace Tali.Mobile.Models;

public static class CustomerMessages
{
    public const string Unexpected = "No fue posible completar la operación. Intenta nuevamente; si continúa, contacta a soporte. No repitas un pago sin revisar antes su historial.";

    public static string Error(Exception error)
    {
        if (error is AuthFailureException authFailure) return authFailure.Diagnostic.UserMessage;
        System.Diagnostics.Debug.WriteLine($"TALI operation failed: {error.GetType().Name} ({error.HResult}).");
        // Do not expose raw exceptions, URLs, identities or server response bodies.
        var details = error.ToString();
        var conflict = KnownConflict(details);
        if (conflict is not null) return conflict;
        if (details.Contains("invalid login", StringComparison.OrdinalIgnoreCase) || details.Contains("invalid_credentials", StringComparison.OrdinalIgnoreCase))
            return "El correo o la contraseña no son correctos. Revisa los datos e intenta nuevamente.";
        if (details.Contains("email_not_confirmed", StringComparison.OrdinalIgnoreCase))
            return "Confirma tu correo con el enlace que recibiste antes de iniciar sesión.";
        if (details.Contains("sobrepago", StringComparison.OrdinalIgnoreCase) || details.Contains("overpay", StringComparison.OrdinalIgnoreCase))
            return "El pago supera el saldo disponible. Actualiza la información y revisa el historial antes de volver a pagar.";
        if (details.Contains("No hay una sesión", StringComparison.OrdinalIgnoreCase) || details.Contains("access token", StringComparison.OrdinalIgnoreCase) || details.Contains("refresh_token", StringComparison.OrdinalIgnoreCase))
            return "Tu sesión necesita renovarse. Inicia sesión nuevamente con tu correo y contraseña.";
        if (error is HttpRequestException or OperationCanceledException or TimeoutException)
            return "No se pudo conectar. Revisa tu conexión e intenta nuevamente. Los cambios pendientes se enviarán cuando se restablezca la conexión.";
        return Unexpected;
    }

    // Authored copy and customer records are not diagnostics. Preserve the full content,
    // including names, notes, links and confirmation consequences, at the dialog boundary.
    public static T BusinessDialog<T>(string customerContent, Func<string, T> show)
        => show(customerContent);

    // Call only for backend/diagnostic sources; never return their raw text.
    public static string Diagnostic(string message)
    {
        var conflict = KnownConflict(message);
        if (conflict is not null) return conflict;
        if (message.Contains("sobrepago", StringComparison.OrdinalIgnoreCase) || message.Contains("overpay", StringComparison.OrdinalIgnoreCase))
            return "Hay un pago que requiere revisión. Actualiza la información y comprueba el saldo y el historial antes de registrar otro pago.";
        if (message.Contains("parcial", StringComparison.OrdinalIgnoreCase) || message.Contains("pendiente", StringComparison.OrdinalIgnoreCase))
            return "Algunos cambios siguen pendientes de envío. Actualiza la información; si continúa, contacta a soporte. Revisa el historial antes de repetir un pago.";
        return Unexpected;
    }

    public static string SyncResult(TaliCloudSyncResult result)
    {
        // A successful transport can still carry partial business outcomes.
        if (KnownConflict(result.Message) is { } conflict) return conflict;
        if (result.Message.Contains("parcial", StringComparison.OrdinalIgnoreCase) ||
            result.Message.Contains("pendiente", StringComparison.OrdinalIgnoreCase) ||
            result.Message.Contains("sobrepago", StringComparison.OrdinalIgnoreCase))
            return Diagnostic(result.Message);
        return result.Success ? "Tu información está actualizada." : "No se pudo actualizar toda la información. Revisa tu conexión y vuelve a intentarlo. Revisa los pagos pendientes antes de repetirlos.";
    }

    private static string? KnownConflict(string details)
    {
        if (details.Contains("AP_PAYMENT_CONFLICT", StringComparison.OrdinalIgnoreCase))
            return "Otro dispositivo registró pagos sobre este saldo. Actualiza la información y compara el historial con tus comprobantes. Tu pago pendiente requiere revisión; no repitas el pago real.";
        if (details.Contains("AP_TOTAL_BELOW_PAYMENTS", StringComparison.OrdinalIgnoreCase))
            return "El total no puede ser menor que los pagos registrados. Actualiza la información y revisa el historial antes de modificar la cuenta.";
        if (details.Contains("AP_ACCOUNT_CLOSED", StringComparison.OrdinalIgnoreCase))
            return "La cuenta ya está cerrada o cancelada. Actualiza la información y revisa el pago pendiente antes de continuar.";
        if (details.Contains("AP_PAYMENT_IMMUTABLE", StringComparison.OrdinalIgnoreCase) || details.Contains("AP_PAYMENT_HISTORY", StringComparison.OrdinalIgnoreCase))
            return "Los pagos conservan su historial. Para corregir un error, cancela únicamente el registro equivocado; no repitas un pago real.";
        if (details.Contains("AP_SUPPLIER_HISTORY", StringComparison.OrdinalIgnoreCase) || details.Contains("AP_ACCOUNT_HISTORY", StringComparison.OrdinalIgnoreCase))
            return "Este registro tiene historial asociado y no puede eliminarse. Conserva los pagos; puedes desactivar el proveedor o cancelar el saldo restante de la cuenta.";
        if (details.Contains("AP_SUPPLIER_NOT_AVAILABLE", StringComparison.OrdinalIgnoreCase) || details.Contains("AP_SUPPLIER_INACTIVE", StringComparison.OrdinalIgnoreCase))
            return "El proveedor ya no está disponible para esta operación. Actualiza la información y selecciona un proveedor activo.";
        if (details.Contains("AP_INVALID_PAYMENT_DATE", StringComparison.OrdinalIgnoreCase) || details.Contains("AP_DOCUMENT_AFTER_PAYMENT", StringComparison.OrdinalIgnoreCase))
            return "Revisa las fechas: el pago no puede ser anterior al documento ni posterior a hoy.";
        if (details.Contains("AP_", StringComparison.OrdinalIgnoreCase))
            return "La cuenta o el pago requiere revisión. Actualiza la información y revisa su historial; si continúa, contacta a soporte. No repitas el pago real.";
        return null;
    }
}
