---
name: notifications
description: "Use when changing src/NzbDrone.Core/Notifications/: adding or editing notification providers, their settings, and event support flags."
---

# Notifications

Learned from this repo's code at `c885fb81f9` by `stangent skills learn` (D439). Code checked every cited line at that commit; the lines may have moved since. Edit or delete any rule you disagree with before committing.

1. A notifier derives from NotificationBase<TSettings> and only overrides the On* hooks it supports; the SupportsOn* flags are derived by reflection from whether the hook is overridden, so never set them by hand.
   - `src/NzbDrone.Core/Notifications/NotificationBase.cs:96`: `public bool SupportsOnGrab => HasConcreteImplementation("OnGrab");`
   - `src/NzbDrone.Core/Notifications/NotificationBase.cs:48`: `public virtual void OnGrab(GrabMessage grabMessage)`
2. Adding a new event type needs a hook and Supports flag in NotificationBase and a matching copy of the flag onto the definition in NotificationFactory, plus a migration adding the column.
   - `src/NzbDrone.Core/Notifications/NotificationBase.cs:108`: `public bool SupportsOnManualInteractionRequired`
   - `src/NzbDrone.Core/Notifications/NotificationFactory.cs:207`: `definition.SupportsOnManualInteractionRequired = provider.SupportsOnManualInteractionRequired;`
3. Settings classes derive from NotificationSettingsBase<T>, define a FluentValidation validator, implement Validate() by wrapping it in NzbDroneValidationResult, and expose fields via [FieldDefinition(order, Label=..., HelpText=...)] using localization keys.
   - `src/NzbDrone.Core/Notifications/Discord/DiscordSettings.cs:91`: `public override NzbDroneValidationResult Validate()`
   - `src/NzbDrone.Core/Notifications/Discord/DiscordSettings.cs:70`: `[FieldDefinition(0, Label = "NotificationsSettingsWebhookUrl"`
   - `src/NzbDrone.Core/Notifications/NotificationSettingsBase.cs:13`: `public abstract NzbDroneValidationResult Validate();`
