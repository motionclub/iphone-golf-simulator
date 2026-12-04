import SwiftUI

/// Settings → Notifications and Rate (in the Settings screen with voice, chat and diagnostics: PartySettingsSections).
struct NotificationSettingsSection: View {
    @Bindable var notify = RetentionNotifications.shared
    var body: some View {
        Section {
            switch notify.status {
            case .notDetermined:
                Button { notify.requestPermission() } label: { Label("Turn on notifications", systemImage: "bell.badge.fill") }
                    .accessibilityIdentifier("notify-turn-on")
            case .denied:
                Label("Notifications are off for this game in your iPhone's Settings.", systemImage: "bell.slash.fill").font(.footnote).foregroundStyle(.secondary)
                Button("Open Settings") { if let url = URL(string: UIApplication.openSettingsURLString) { UIApplication.shared.open(url) } }
                    .accessibilityIdentifier("notify-open-settings")
            default: EmptyView()
            }
            Toggle("Daily Challenge reminders", isOn: $notify.dailyOn).accessibilityIdentifier("notify-daily")
            Toggle("Come-back reminders", isOn: $notify.comebackOn).accessibilityIdentifier("notify-comeback")
            Button { ReviewPrompter.shared.rateTapped() } label: { Label("Rate MotionSports", systemImage: "star.fill") }
                .accessibilityIdentifier("rate-app")
        } header: { Text("Notifications") } footer: {
            Text("Daily Challenge: when a new one is live and a few hours before it ends at midnight Eastern. Come-back: every few days when you haven't played, then we stop. Never between 9 PM and 9 AM.")
        }
        .onAppear { notify.refreshStatus() }
    }
}
