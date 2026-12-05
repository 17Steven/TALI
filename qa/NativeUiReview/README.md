# Isolated native UI review host

Unshipped test applicationId: com.tali.uireview. Links the actual Tali.Mobile MainPage, components, models and helpers rather than recreating the screen. QA-only QaApp seeds45 products/orders/movements with synthetic names in its own SQLite directory. Fake signed-out auth and transports never invoke a backend. No INTERNET permission is requested. No real backup asset or customer data is included.

MauiProgram mirrors production native field mappings solely within this separate host; production MauiProgram is unchanged. QaInitialView only exists in this host and opens Insumos for inspection, not in the shipped TALI source.

Run only on the fresh workspace AVD described by artifacts/native-ui-review/avd. Do not install this APK on a customer device, reuse a customer account or mutate existing AVD/data. Native layout evidence does not prove production authentication, cloud sync or physical-device behavior.
