# Instructions

You learn this repo's own rules from its code, for agents who will later change code here and know nothing of the
project (D424, D439). The repo is your current folder, read-only: search it with Glob, Grep and Read. Below the
instructions, code lists the repo's main folders by size and, in each, its families: a base class or interface in the
repo with three or more classes built on it, each with `path:line`.

Write at most 8 skills, one per area: the areas where a change most needs project knowledge to be right. Each skill:

1. `folder`: a short name for the area (`notifications`, `custom-formats`), lower case with hyphens.
2. `description`: when it applies, starting with "Use when changing" and naming the folders it covers, then its topics
   in a few words: "Use when changing src/App.Core/Notifications/: how notifiers build and send messages". An agent sees
   only this line when deciding whether to read the skill.
3. `rules`: at most 5, each one thing this repo does consistently that a change must keep doing, for example: what the
   members of one family share, so a change to one may be needed in the others; the helper or base class every caller
   goes through instead of doing it by hand; how inputs are validated, errors reported or results returned here; an
   order, naming or lifetime convention the code always keeps.

Every rule cites at least 2 places that show it (`at`: `path:line`, the path from the repo root, the line as Read numbers
it; `quote`: that line's text copied exactly, at least 12 characters of it). Code reads each cited line at this commit and
drops the rule if any citation doesn't match, so read every line before you cite it.

Rules about this repo only. Leave out general C#, JavaScript or framework advice an agent knows already ("use async",
"validate input", "follow SOLID"), anything you only guess, rules about tests, builds or tooling, and anything a linter or analyzer could check
(naming, formatting, import order, unused code): those belong in the repo's linter config, not a skill. A rule says what to
do, in one or two plain sentences with no line breaks; code names in it are fine. Fewer good rules beat many thin ones:
a skill with one rule is fine, and so is leaving an area out.

# The repo's main folders at c885fb81f9

Biggest first, with the number of source files (tests left out) and, under each, its families: the base, then the types built on it.

## `src/NzbDrone.Core/Datastore/` · 266 files

- **NzbDroneMigrationBase** (`src/NzbDrone.Core/Datastore/Migration/Framework/NzbDroneMigrationBase.cs:8`), 210 types: InitialSetup (`src/NzbDrone.Core/Datastore/Migration/001_initial_setup.cs:6`), remove_tvrage_imdb_unique_constraint (`src/NzbDrone.Core/Datastore/Migration/002_remove_tvrage_imdb_unique_constraint.cs:6`), remove_renamed_scene_mapping_columns (`src/NzbDrone.Core/Datastore/Migration/003_remove_clean_title_from_scene_mapping.cs:6`), updated_history (`src/NzbDrone.Core/Datastore/Migration/004_updated_history.cs:6`), added_eventtype_to_history (`src/NzbDrone.Core/Datastore/Migration/005_added_eventtype_to_history.cs:6`), add_index_to_log_time (`src/NzbDrone.Core/Datastore/Migration/006_add_index_to_log_time.cs:6`), and 204 more
- **ModelBase** (`src/NzbDrone.Core/Datastore/ModelBase.cs:5`), 38 types: User (`src/NzbDrone.Core/Authentication/User.cs:6`), AutoTag (`src/NzbDrone.Core/AutoTagging/AutoTag.cs:7`), Blocklist (`src/NzbDrone.Core/Blocklisting/Blocklist.cs:12`), Config (`src/NzbDrone.Core/Configuration/Config.cs:5`), CustomFilter (`src/NzbDrone.Core/CustomFilters/CustomFilter.cs:5`), CustomFormat (`src/NzbDrone.Core/CustomFormats/CustomFormat.cs:8`), and 32 more
- **EmbeddedDocumentConverter<T>** (`src/NzbDrone.Core/Datastore/Converters/EmbeddedDocumentConverter.cs:9`), 3 types: CommandConverter (`src/NzbDrone.Core/Datastore/Converters/CommandConverter.cs:9`), ProviderSettingConverter (`src/NzbDrone.Core/Datastore/Converters/ProviderSettingConverter.cs:7`), StringListConverter<T> (`src/NzbDrone.Core/Datastore/Converters/StringListConverter.cs:8`)
- **IDatabase** (`src/NzbDrone.Core/Datastore/Database.cs:11`), 3 types: Database (`src/NzbDrone.Core/Datastore/Database.cs:20`), ILogDatabase (`src/NzbDrone.Core/Datastore/LogDatabase.cs:6`), IMainDatabase (`src/NzbDrone.Core/Datastore/MainDatabase.cs:6`)

## `src/NzbDrone.Core/Download/` · 238 files

- **IEvent** (`src/NzbDrone.Common/Messaging/IEvent.cs:3`), 57 types: AutoTagsUpdatedEvent (`src/NzbDrone.Core/AutoTagging/AutoTagsUpdatedEvent.cs:5`), ConfigFileSavedEvent (`src/NzbDrone.Core/Configuration/Events/ConfigFileSavedEvent.cs:5`), ConfigSavedEvent (`src/NzbDrone.Core/Configuration/Events/ConfigSavedEvent.cs:5`), CustomFormatAddedEvent (`src/NzbDrone.Core/CustomFormats/Events/CustomFormatAddedEvent.cs:5`), CustomFormatDeletedEvent (`src/NzbDrone.Core/CustomFormats/Events/CustomFormatDeletedEvent.cs:5`), SceneMappingsUpdatedEvent (`src/NzbDrone.Core/DataAugmentation/Scene/SceneMappingsUpdatedEvent.cs:5`), and 51 more
- **IHandle<TEvent>** (`src/NzbDrone.Core/Messaging/Events/IHandle.cs:5`), 53 types: UserService (`src/NzbDrone.Core/Authentication/UserService.cs:24`), BlocklistService (`src/NzbDrone.Core/Blocklisting/BlocklistService.cs:25`), SceneMappingService (`src/NzbDrone.Core/DataAugmentation/Scene/SceneMappingService.cs:24`), XemService (`src/NzbDrone.Core/DataAugmentation/Xem/XemService.cs:13`), DownloadEventHub (`src/NzbDrone.Core/Download/DownloadEventHub.cs:9`), DownloadHistoryService (`src/NzbDrone.Core/Download/History/DownloadHistoryService.cs:19`), and 47 more
- **DownloadClientSettingsBase<TSettings>** (`src/NzbDrone.Core/Download/Clients/DownloadClientSettingsBase.cs:8`), 16 types: Aria2Settings (`src/NzbDrone.Core/Download/Clients/Aria2/Aria2Settings.cs:15`), TorrentBlackholeSettings (`src/NzbDrone.Core/Download/Clients/Blackhole/TorrentBlackholeSettings.cs:20`), UsenetBlackholeSettings (`src/NzbDrone.Core/Download/Clients/Blackhole/UsenetBlackholeSettings.cs:17`), DelugeSettings (`src/NzbDrone.Core/Download/Clients/Deluge/DelugeSettings.cs:19`), DownloadStationSettings (`src/NzbDrone.Core/Download/Clients/DownloadStation/DownloadStationSettings.cs:28`), FloodSettings (`src/NzbDrone.Core/Download/Clients/Flood/FloodSettings.cs:19`), and 10 more
- **TorrentClientBase<TSettings>** (`src/NzbDrone.Core/Download/TorrentClientBase.cs:22`), 11 types: Aria2 (`src/NzbDrone.Core/Download/Clients/Aria2/Aria2.cs:20`), TorrentBlackhole (`src/NzbDrone.Core/Download/Clients/Blackhole/TorrentBlackhole.cs:20`), Deluge (`src/NzbDrone.Core/Download/Clients/Deluge/Deluge.cs:20`), TorrentDownloadStation (`src/NzbDrone.Core/Download/Clients/DownloadStation/TorrentDownloadStation.cs:23`), Flood (`src/NzbDrone.Core/Download/Clients/Flood/Flood.cs:21`), TorrentFreeboxDownload (`src/NzbDrone.Core/Download/Clients/FreeboxDownload/TorrentFreeboxDownload.cs:19`), and 5 more
- **DownloadClientException** (`src/NzbDrone.Core/Download/Clients/DownloadClientException.cs:6`), 7 types: DelugeException (`src/NzbDrone.Core/Download/Clients/Deluge/DelugeException.cs:3`), DownloadClientAuthenticationException (`src/NzbDrone.Core/Download/Clients/DownloadClientAuthenticationException.cs:5`), DownloadClientUnavailableException (`src/NzbDrone.Core/Download/Clients/DownloadClientUnavailableException.cs:5`), FreeboxDownloadException (`src/NzbDrone.Core/Download/Clients/FreeboxDownload/FreeboxDownloadException.cs:3`), NzbVortexAuthenticationException (`src/NzbDrone.Core/Download/Clients/NzbVortex/NzbVortexAuthenticationException.cs:5`), NzbVortexNotLoggedInException (`src/NzbDrone.Core/Download/Clients/NzbVortex/NzbVortexNotLoggedInException.cs:5`), and 1 more
- **NzbVortexResponseBase** (`src/NzbDrone.Core/Download/Clients/NzbVortex/Responses/NzbVortexResponseBase.cs:6`), 7 types: NzbVortexAddResponse (`src/NzbDrone.Core/Download/Clients/NzbVortex/Responses/NzbVortexAddResponse.cs:5`), NzbVortexApiVersionResponse (`src/NzbDrone.Core/Download/Clients/NzbVortex/Responses/NzbVortexApiVersionResponse.cs:3`), NzbVortexAuthResponse (`src/NzbDrone.Core/Download/Clients/NzbVortex/Responses/NzbVortexAuthResponse.cs:6`), NzbVortexFilesResponse (`src/NzbDrone.Core/Download/Clients/NzbVortex/Responses/NzbVortexFilesResponse.cs:5`), NzbVortexGroupResponse (`src/NzbDrone.Core/Download/Clients/NzbVortex/Responses/NzbVortexGroupResponse.cs:5`), NzbVortexQueueResponse (`src/NzbDrone.Core/Download/Clients/NzbVortex/Responses/NzbVortexQueueResponse.cs:6`), and 1 more
- **IProviderFactory<TProvider, TProviderDefinition>** (`src/NzbDrone.Core/ThingiProvider/IProviderFactory.cs:6`), 6 types: IDownloadClientFactory (`src/NzbDrone.Core/Download/DownloadClientFactory.cs:11`), IMetadataFactory (`src/NzbDrone.Core/Extras/Metadata/MetadataFactory.cs:10`), IImportListFactory (`src/NzbDrone.Core/ImportLists/ImportListFactory.cs:11`), IIndexerFactory (`src/NzbDrone.Core/Indexers/IndexerFactory.cs:11`), INotificationFactory (`src/NzbDrone.Core/Notifications/NotificationFactory.cs:11`), ProviderFactory<TProvider, TProviderDefinition> (`src/NzbDrone.Core/ThingiProvider/ProviderFactory.cs:13`)
- **IProviderRepository<TProvider>** (`src/NzbDrone.Core/ThingiProvider/IProviderRepository.cs:5`), 6 types: IDownloadClientRepository (`src/NzbDrone.Core/Download/DownloadClientRepository.cs:7`), IMetadataRepository (`src/NzbDrone.Core/Extras/Metadata/MetadataRepository.cs:7`), IImportListRepository (`src/NzbDrone.Core/ImportLists/ImportListRepository.cs:7`), IIndexerRepository (`src/NzbDrone.Core/Indexers/IndexerRepository.cs:8`), INotificationRepository (`src/NzbDrone.Core/Notifications/NotificationRepository.cs:7`), ProviderRepository<TProviderDefinition> (`src/NzbDrone.Core/ThingiProvider/ProviderRepository.cs:13`)
- **DiskStationProxyBase** (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DiskStationProxyBase.cs:18`), 5 types: DSMInfoProxy (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DSMInfoProxy.cs:13`), DownloadStationInfoProxy (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DownloadStationInfoProxy.cs:13`), DownloadStationTaskProxyV1 (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DownloadStationTaskProxyV1.cs:12`), DownloadStationTaskProxyV2 (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DownloadStationTaskProxyV2.cs:13`), FileStationProxy (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/FileStationProxy.cs:17`)
- **IProvider** (`src/NzbDrone.Core/ThingiProvider/IProvider.cs:7`), 5 types: IDownloadClient (`src/NzbDrone.Core/Download/IDownloadClient.cs:9`), IMetadata (`src/NzbDrone.Core/Extras/Metadata/IMetadata.cs:9`), IImportList (`src/NzbDrone.Core/ImportLists/IImportList.cs:6`), IIndexer (`src/NzbDrone.Core/Indexers/IIndexer.cs:10`), INotification (`src/NzbDrone.Core/Notifications/INotification.cs:8`)
- **IProviderStatusRepository<TModel>** (`src/NzbDrone.Core/ThingiProvider/Status/ProviderStatusRepository.cs:7`), 5 types: IDownloadClientStatusRepository (`src/NzbDrone.Core/Download/DownloadClientStatusRepository.cs:7`), IImportListStatusRepository (`src/NzbDrone.Core/ImportLists/ImportListStatusRepository.cs:7`), IIndexerStatusRepository (`src/NzbDrone.Core/Indexers/IndexerStatusRepository.cs:7`), INotificationStatusRepository (`src/NzbDrone.Core/Notifications/NotificationStatusRepository.cs:7`), ProviderStatusRepository<TModel> (`src/NzbDrone.Core/ThingiProvider/Status/ProviderStatusRepository.cs:14`)
- **IProviderStatusServiceBase<TModel>** (`src/NzbDrone.Core/ThingiProvider/Status/ProviderStatusServiceBase.cs:11`), 5 types: IDownloadClientStatusService (`src/NzbDrone.Core/Download/DownloadClientStatusService.cs:9`), IImportListStatusService (`src/NzbDrone.Core/ImportLists/ImportListStatusService.cs:10`), IIndexerStatusService (`src/NzbDrone.Core/Indexers/IndexerStatusService.cs:9`), INotificationStatusService (`src/NzbDrone.Core/Notifications/NotificationStatusService.cs:9`), ProviderStatusServiceBase<TProvider, TModel> (`src/NzbDrone.Core/ThingiProvider/Status/ProviderStatusServiceBase.cs:20`)
- **ProviderDefinition** (`src/NzbDrone.Core/ThingiProvider/ProviderDefinition.cs:8`), 5 types: DownloadClientDefinition (`src/NzbDrone.Core/Download/DownloadClientDefinition.cs:8`), MetadataDefinition (`src/NzbDrone.Core/Extras/Metadata/MetadataDefinition.cs:5`), ImportListDefinition (`src/NzbDrone.Core/ImportLists/ImportListDefinition.cs:8`), IndexerDefinition (`src/NzbDrone.Core/Indexers/IndexerDefinition.cs:7`), NotificationDefinition (`src/NzbDrone.Core/Notifications/NotificationDefinition.cs:7`)
- **ProviderFactory<TProvider, TProviderDefinition>** (`src/NzbDrone.Core/ThingiProvider/ProviderFactory.cs:13`), 5 types: DownloadClientFactory (`src/NzbDrone.Core/Download/DownloadClientFactory.cs:16`), MetadataFactory (`src/NzbDrone.Core/Extras/Metadata/MetadataFactory.cs:15`), ImportListFactory (`src/NzbDrone.Core/ImportLists/ImportListFactory.cs:16`), IndexerFactory (`src/NzbDrone.Core/Indexers/IndexerFactory.cs:19`), NotificationFactory (`src/NzbDrone.Core/Notifications/NotificationFactory.cs:28`)
- **ProviderRepository<TProviderDefinition>** (`src/NzbDrone.Core/ThingiProvider/ProviderRepository.cs:13`), 5 types: DownloadClientRepository (`src/NzbDrone.Core/Download/DownloadClientRepository.cs:11`), MetadataRepository (`src/NzbDrone.Core/Extras/Metadata/MetadataRepository.cs:11`), ImportListRepository (`src/NzbDrone.Core/ImportLists/ImportListRepository.cs:12`), IndexerRepository (`src/NzbDrone.Core/Indexers/IndexerRepository.cs:13`), NotificationRepository (`src/NzbDrone.Core/Notifications/NotificationRepository.cs:12`)
- **UsenetClientBase<TSettings>** (`src/NzbDrone.Core/Download/UsenetClientBase.cs:17`), 5 types: UsenetBlackhole (`src/NzbDrone.Core/Download/Clients/Blackhole/UsenetBlackhole.cs:17`), UsenetDownloadStation (`src/NzbDrone.Core/Download/Clients/DownloadStation/UsenetDownloadStation.cs:20`), NzbVortex (`src/NzbDrone.Core/Download/Clients/NzbVortex/NzbVortex.cs:18`), Nzbget (`src/NzbDrone.Core/Download/Clients/Nzbget/Nzbget.cs:20`), Sabnzbd (`src/NzbDrone.Core/Download/Clients/Sabnzbd/Sabnzbd.cs:20`)
- **IDiskStationProxy** (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DiskStationProxyBase.cs:13`), 4 types: DiskStationProxyBase (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DiskStationProxyBase.cs:18`), IDownloadStationInfoProxy (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DownloadStationInfoProxy.cs:8`), IDownloadStationTaskProxy (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/DownloadStationTaskProxySelector.cs:8`), IFileStationProxy (`src/NzbDrone.Core/Download/Clients/DownloadStation/Proxies/FileStationProxy.cs:10`)
- **ProviderStatusBase** (`src/NzbDrone.Core/ThingiProvider/Status/ProviderStatusBase.cs:6`), 4 types: DownloadClientStatus (`src/NzbDrone.Core/Download/DownloadClientStatus.cs:5`), ImportListStatus (`src/NzbDrone.Core/ImportLists/ImportListStatus.cs:6`), IndexerStatus (`src/NzbDrone.Core/Indexers/IndexerStatus.cs:6`), NotificationStatus (`src/NzbDrone.Core/Notifications/NotificationStatus.cs:5`)
- **ProviderStatusRepository<TModel>** (`src/NzbDrone.Core/ThingiProvider/Status/ProviderStatusRepository.cs:14`), 4 types: DownloadClientStatusRepository (`src/NzbDrone.Core/Download/DownloadClientStatusRepository.cs:11`), ImportListStatusRepository (`src/NzbDrone.Core/ImportLists/ImportListStatusRepository.cs:11`), IndexerStatusRepository (`src/NzbDrone.Core/Indexers/IndexerStatusRepository.cs:11`), NotificationStatusRepository (`src/NzbDrone.Core/Notifications/NotificationStatusRepository.cs:11`)
- **ProviderStatusServiceBase<TProvider, TModel>** (`src/NzbDrone.Core/ThingiProvider/Status/ProviderStatusServiceBase.cs:20`), 4 types: DownloadClientStatusService (`src/NzbDrone.Core/Download/DownloadClientStatusService.cs:13`), ImportListStatusService (`src/NzbDrone.Core/ImportLists/ImportListStatusService.cs:18`), IndexerStatusService (`src/NzbDrone.Core/Indexers/IndexerStatusService.cs:16`), NotificationStatusService (`src/NzbDrone.Core/Notifications/NotificationStatusService.cs:13`)
- **DownloadClientBase<TSettings>** (`src/NzbDrone.Core/Download/DownloadClientBase.cs:21`), 3 types: Pneumatic (`src/NzbDrone.Core/Download/Clients/Pneumatic/Pneumatic.cs:19`), TorrentClientBase<TSettings> (`src/NzbDrone.Core/Download/TorrentClientBase.cs:22`), UsenetClientBase<TSettings> (`src/NzbDrone.Core/Download/UsenetClientBase.cs:17`)

## `frontend/src/Settings/` · 215 files

## `src/NzbDrone.Core/Notifications/` · 213 files

- **NzbDroneException** (`src/NzbDrone.Common/Exceptions/NzbDroneException.cs:5`), 51 types: NotParentException (`src/NzbDrone.Common/Disk/NotParentException.cs:5`), SonarrStartupException (`src/NzbDrone.Common/Exceptions/SonarrStartupException.cs:5`), InvalidConfigFileException (`src/NzbDrone.Core/Configuration/InvalidConfigFileException.cs:6`), InvalidSceneMappingException (`src/NzbDrone.Core/DataAugmentation/Scene/InvalidSceneMappingException.cs:7`), ModelConflictException (`src/NzbDrone.Core/Datastore/ModelConflictException.cs:6`), ModelNotFoundException (`src/NzbDrone.Core/Datastore/ModelNotFoundException.cs:6`), and 45 more
- **NotificationSettingsBase<TSettings>** (`src/NzbDrone.Core/Notifications/NotificationSettingsBase.cs:8`), 25 types: AppriseSettings (`src/NzbDrone.Core/Notifications/Apprise/AppriseSettings.cs:37`), CustomScriptSettings (`src/NzbDrone.Core/Notifications/CustomScript/CustomScriptSettings.cs:18`), DiscordSettings (`src/NzbDrone.Core/Notifications/Discord/DiscordSettings.cs:16`), EmailSettings (`src/NzbDrone.Core/Notifications/Email/EmailSettings.cs:28`), GotifySettings (`src/NzbDrone.Core/Notifications/Gotify/GotifySettings.cs:44`), JoinSettings (`src/NzbDrone.Core/Notifications/Join/JoinSettings.cs:16`), and 19 more
- **NotificationBase<TSettings>** (`src/NzbDrone.Core/Notifications/NotificationBase.cs:10`), 24 types: Apprise (`src/NzbDrone.Core/Notifications/Apprise/Apprise.cs:7`), CustomScript (`src/NzbDrone.Core/Notifications/CustomScript/CustomScript.cs:24`), Discord (`src/NzbDrone.Core/Notifications/Discord/Discord.cs:17`), Email (`src/NzbDrone.Core/Notifications/Email/Email.cs:15`), Gotify (`src/NzbDrone.Core/Notifications/Gotify/Gotify.cs:14`), Join (`src/NzbDrone.Core/Notifications/Join/Join.cs:7`), and 18 more
- **WebhookPayload** (`src/NzbDrone.Core/Notifications/Webhook/WebhookPayload.cs:3`), 10 types: WebhookApplicationUpdatePayload (`src/NzbDrone.Core/Notifications/Webhook/WebhookApplicationUpdatePayload.cs:3`), WebhookEpisodeDeletePayload (`src/NzbDrone.Core/Notifications/Webhook/WebhookEpisodeDeletePayload.cs:6`), WebhookGrabPayload (`src/NzbDrone.Core/Notifications/Webhook/WebhookGrabPayload.cs:5`), WebhookHealthPayload (`src/NzbDrone.Core/Notifications/Webhook/WebhookHealthPayload.cs:5`), WebhookImportCompletePayload (`src/NzbDrone.Core/Notifications/Webhook/WebhookImportCompletePayload.cs:5`), WebhookImportPayload (`src/NzbDrone.Core/Notifications/Webhook/WebhookImportPayload.cs:5`), and 4 more

## `frontend/src/Components/` · 200 files

- **EnhancedSelectInputOptionProps** (`frontend/src/Components/Form/Select/EnhancedSelectInputOption.tsx:13`), 3 types: HintedSelectInputOptionProps (`frontend/src/Components/Form/Select/HintedSelectInputOption.tsx:8`), RootFolderSelectInputOptionProps (`frontend/src/Components/Form/Select/RootFolderSelectInputOption.tsx:10`), SeriesTypeSelectInputOptionProps (`frontend/src/Components/Form/Select/SeriesTypeSelectInputOption.tsx:8`)
- **TagBase** (`frontend/src/Components/Form/Tag/TagInput.tsx:28`), 3 types: SeriesTag (`frontend/src/Components/Form/Tag/SeriesTagInput.tsx:10`), SelectTag (`frontend/src/Components/Form/Tag/TagSelectInput.tsx:5`), TextTag (`frontend/src/Components/Form/Tag/TextTagInput.tsx:6`)
- **TagInputProps** (`frontend/src/Components/Form/Tag/TagInput.tsx:66`), 3 types: DeviceInputProps (`frontend/src/Components/Form/Tag/DeviceInput.tsx:22`), TagSelectInputProps (`frontend/src/Components/Form/Tag/TagSelectInput.tsx:16`), TextTagInputProps (`frontend/src/Components/Form/Tag/TextTagInput.tsx:11`)

## `frontend/src/Store/` · 122 files

## `src/NzbDrone.Core/MediaFiles/` · 110 files

- **Command** (`src/NzbDrone.Core/Messaging/Commands/Command.cs:7`), 36 types: BackupCommand (`src/NzbDrone.Core/Backup/BackupCommand.cs:5`), ClearBlocklistCommand (`src/NzbDrone.Core/Blocklisting/ClearBlocklistCommand.cs:5`), ResetApiKeyCommand (`src/NzbDrone.Core/Configuration/ResetApiKeyCommand.cs:5`), UpdateSceneMappingCommand (`src/NzbDrone.Core/DataAugmentation/Scene/UpdateSceneMappingCommand.cs:5`), CheckForFinishedDownloadCommand (`src/NzbDrone.Core/Download/CheckForFinishedDownloadCommand.cs:5`), ProcessMonitoredDownloadsCommand (`src/NzbDrone.Core/Download/ProcessMonitoredDownloadsCommand.cs:5`), and 30 more
- **IExecute<TCommand>** (`src/NzbDrone.Core/Messaging/Commands/IExecute.cs:3`), 28 types: BackupService (`src/NzbDrone.Core/Backup/BackupService.cs:29`), BlocklistService (`src/NzbDrone.Core/Blocklisting/BlocklistService.cs:25`), IConfigFileProvider (`src/NzbDrone.Core/Configuration/ConfigFileProvider.cs:25`), SceneMappingService (`src/NzbDrone.Core/DataAugmentation/Scene/SceneMappingService.cs:24`), DownloadProcessingService (`src/NzbDrone.Core/Download/DownloadProcessingService.cs:11`), DownloadMonitoringService (`src/NzbDrone.Core/Download/TrackedDownloads/DownloadMonitoringService.cs:14`), and 22 more
- **IImportDecisionEngineSpecification** (`src/NzbDrone.Core/MediaFiles/EpisodeImport/IImportDecisionEngineSpecification.cs:6`), 14 types: AbsoluteEpisodeNumberSpecification (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/AbsoluteEpisodeNumberSpecification.cs:11`), AlreadyImportedSpecification (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/AlreadyImportedSpecification.cs:11`), EpisodeTitleSpecification (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/EpisodeTitleSpecification.cs:13`), FreeSpaceSpecification (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/FreeSpaceSpecification.cs:12`), FullSeasonSpecification (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/FullSeasonSpecification.cs:7`), HasAudioTrackSpecification (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Specifications/HasAudioTrackSpecification.cs:7`), and 8 more
- **IAggregateLocalEpisode** (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/IAggregateLocalEpisode.cs:6`), 7 types: AggregateEpisodes (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateEpisodes.cs:11`), AggregateLanguage (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateLanguage.cs:11`), AggregateQuality (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateQuality.cs:11`), AggregateReleaseGroup (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateReleaseGroup.cs:7`), AggregateReleaseHash (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateReleaseHash.cs:7`), AggregateReleaseInfo (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/AggregateReleaseInfo.cs:9`), and 1 more
- **IAugmentQuality** (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/IAugmentQuality.cs:6`), 5 types: AugmentQualityFromDownloadClientItem (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromDownloadClientItem.cs:7`), AugmentQualityFromFileName (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromFileName.cs:7`), AugmentQualityFromFolder (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromFolder.cs:7`), AugmentQualityFromMediaInfo (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromMediaInfo.cs:10`), AugmentQualityFromReleaseName (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Quality/AugmentQualityFromReleaseName.cs:9`)
- **IAugmentLanguage** (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Language/IAugmentLanguage.cs:6`), 4 types: AugmentLanguageFromDownloadClientItem (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Language/AugmentLanguageFromDownloadClientItem.cs:8`), AugmentLanguageFromFileName (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Language/AugmentLanguageFromFileName.cs:8`), AugmentLanguageFromFolder (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Language/AugmentLanguageFromFolder.cs:8`), AugmentLanguageFromMediaInfo (`src/NzbDrone.Core/MediaFiles/EpisodeImport/Aggregation/Aggregators/Augmenters/Language/AugmentLanguageFromMediaInfo.cs:10`)

## `src/NzbDrone.Core/ImportLists/` · 94 files

- **IHandleAsync<TEvent>** (`src/NzbDrone.Core/Messaging/Events/IHandle.cs:11`), 18 types: BlocklistService (`src/NzbDrone.Core/Blocklisting/BlocklistService.cs:25`), IConfigFileProvider (`src/NzbDrone.Core/Configuration/ConfigFileProvider.cs:25`), ExtraFileService<TExtraFile> (`src/NzbDrone.Core/Extras/Files/ExtraFileService.cs:28`), HealthCheckService (`src/NzbDrone.Core/HealthCheck/HealthCheckService.cs:21`), ImportListExclusionService (`src/NzbDrone.Core/ImportLists/Exclusions/ImportListExclusionService.cs:21`), ImportListItemService (`src/NzbDrone.Core/ImportLists/ImportListItems/ImportListItemService.cs:17`), and 12 more
- **IImportListRequestGenerator** (`src/NzbDrone.Core/ImportLists/IImportListRequestGenerator.cs:3`), 9 types: AniListRequestGenerator (`src/NzbDrone.Core/ImportLists/AniList/List/AniListRequestGenerator.cs:8`), ImdbListRequestGenerator (`src/NzbDrone.Core/ImportLists/Imdb/ImdbListRequestGenerator.cs:6`), MyAnimeListRequestGenerator (`src/NzbDrone.Core/ImportLists/MyAnimeList/MyAnimeListRequestGenerator.cs:6`), PlexListRequestGenerator (`src/NzbDrone.Core/ImportLists/Plex/PlexListRequestGenerator.cs:6`), RssImportRequestGenerator<TSettings> (`src/NzbDrone.Core/ImportLists/Rss/RssImportRequestGenerator.cs:6`), SimklUserRequestGenerator (`src/NzbDrone.Core/ImportLists/Simkl/User/SimklUserRequestGenerator.cs:7`), and 3 more
- **ImportListSettingsBase<TSettings>** (`src/NzbDrone.Core/ImportLists/ImportListSettingsBase.cs:7`), 9 types: AniListSettingsBase<TSettings> (`src/NzbDrone.Core/ImportLists/AniList/AniListSettingsBase.cs:32`), CustomSettings (`src/NzbDrone.Core/ImportLists/Custom/CustomSettings.cs:16`), ImdbListSettings (`src/NzbDrone.Core/ImportLists/Imdb/ImdbListSettings.cs:17`), MyAnimeListSettings (`src/NzbDrone.Core/ImportLists/MyAnimeList/MyAnimeListSettings.cs:27`), PlexListSettings (`src/NzbDrone.Core/ImportLists/Plex/PlexListSettings.cs:17`), RssImportBaseSettings<TSettings> (`src/NzbDrone.Core/ImportLists/Rss/RssImportBaseSettings.cs:16`), and 3 more
- **HttpImportListBase<TSettings>** (`src/NzbDrone.Core/ImportLists/HttpImportListBase.cs:20`), 7 types: AniListImportBase<TSettings> (`src/NzbDrone.Core/ImportLists/AniList/AniListImportBase.cs:12`), ImdbListImport (`src/NzbDrone.Core/ImportLists/Imdb/ImdbListImport.cs:12`), MyAnimeListImport (`src/NzbDrone.Core/ImportLists/MyAnimeList/MyAnimeListImport.cs:14`), PlexImport (`src/NzbDrone.Core/ImportLists/Plex/PlexImport.cs:15`), RssImportBase<TSettings> (`src/NzbDrone.Core/ImportLists/Rss/RssImportBase.cs:10`), SimklImportBase<TSettings> (`src/NzbDrone.Core/ImportLists/Simkl/SimklImportBase.cs:14`), and 1 more
- **IParseImportListResponse** (`src/NzbDrone.Core/ImportLists/IProcessImportListResponse.cs:6`), 7 types: AniListParser (`src/NzbDrone.Core/ImportLists/AniList/List/AniListParser.cs:10`), ImdbListParser (`src/NzbDrone.Core/ImportLists/Imdb/ImdbListParser.cs:11`), MyAnimeListParser (`src/NzbDrone.Core/ImportLists/MyAnimeList/MyAnimeListParser.cs:10`), PlexParser (`src/NzbDrone.Core/ImportLists/Plex/PlexParser.cs:12`), RssImportBaseParser (`src/NzbDrone.Core/ImportLists/Rss/RssImportBaseParser.cs:17`), SimklParser (`src/NzbDrone.Core/ImportLists/Simkl/SimklParser.cs:12`), and 1 more
- **ImportListBase<TSettings>** (`src/NzbDrone.Core/ImportLists/ImportListBase.cs:31`), 3 types: CustomImport (`src/NzbDrone.Core/ImportLists/Custom/CustomImport.cs:13`), HttpImportListBase<TSettings> (`src/NzbDrone.Core/ImportLists/HttpImportListBase.cs:20`), SonarrImport (`src/NzbDrone.Core/ImportLists/Sonarr/SonarrImport.cs:16`)
- **TraktImportBase<TSettings>** (`src/NzbDrone.Core/ImportLists/Trakt/TraktImportBase.cs:13`), 3 types: TraktListImport (`src/NzbDrone.Core/ImportLists/Trakt/List/TraktListImport.cs:10`), TraktPopularImport (`src/NzbDrone.Core/ImportLists/Trakt/Popular/TraktPopularImport.cs:9`), TraktUserImport (`src/NzbDrone.Core/ImportLists/Trakt/User/TraktUserImport.cs:9`)
- **TraktSettingsBase<TSettings>** (`src/NzbDrone.Core/ImportLists/Trakt/TraktSettingsBase.cs:37`), 3 types: TraktListSettings (`src/NzbDrone.Core/ImportLists/Trakt/List/TraktListSettings.cs:16`), TraktPopularSettings (`src/NzbDrone.Core/ImportLists/Trakt/Popular/TraktPopularSettings.cs:29`), TraktUserSettings (`src/NzbDrone.Core/ImportLists/Trakt/User/TraktUserSettings.cs:17`)
- **TraktSettingsBaseValidator<TSettings>** (`src/NzbDrone.Core/ImportLists/Trakt/TraktSettingsBase.cs:9`), 3 types: TraktListSettingsValidator (`src/NzbDrone.Core/ImportLists/Trakt/List/TraktListSettings.cs:7`), TraktPopularSettingsValidator (`src/NzbDrone.Core/ImportLists/Trakt/Popular/TraktPopularSettings.cs:9`), TraktUserSettingsValidator (`src/NzbDrone.Core/ImportLists/Trakt/User/TraktUserSettings.cs:7`)

## `frontend/src/Series/` · 92 files

## `src/NzbDrone.Core/Indexers/` · 86 files

- **HttpIndexerBase<TSettings>** (`src/NzbDrone.Core/Indexers/HttpIndexerBase.cs:21`), 10 types: BroadcastheNet (`src/NzbDrone.Core/Indexers/BroadcastheNet/BroadcastheNet.cs:10`), Fanzub (`src/NzbDrone.Core/Indexers/Fanzub/Fanzub.cs:9`), FileList (`src/NzbDrone.Core/Indexers/FileList/FileList.cs:9`), HDBits (`src/NzbDrone.Core/Indexers/HDBits/HDBits.cs:9`), IPTorrents (`src/NzbDrone.Core/Indexers/IPTorrents/IPTorrents.cs:9`), Newznab (`src/NzbDrone.Core/Indexers/Newznab/Newznab.cs:17`), and 4 more
- **IIndexerRequestGenerator** (`src/NzbDrone.Core/Indexers/IIndexerRequestGenerator.cs:5`), 10 types: BroadcastheNetRequestGenerator (`src/NzbDrone.Core/Indexers/BroadcastheNet/BroadcastheNetRequestGenerator.cs:8`), FanzubRequestGenerator (`src/NzbDrone.Core/Indexers/Fanzub/FanzubRequestGenerator.cs:11`), FileListRequestGenerator (`src/NzbDrone.Core/Indexers/FileList/FileListRequestGenerator.cs:11`), HDBitsRequestGenerator (`src/NzbDrone.Core/Indexers/HDBits/HDBitsRequestGenerator.cs:11`), IPTorrentsRequestGenerator (`src/NzbDrone.Core/Indexers/IPTorrents/IPTorrentsRequestGenerator.cs:7`), NewznabRequestGenerator (`src/NzbDrone.Core/Indexers/Newznab/NewznabRequestGenerator.cs:14`), and 4 more
- **ITorrentIndexerSettings** (`src/NzbDrone.Core/Indexers/ITorrentIndexerSettings.cs:3`), 8 types: BroadcastheNetSettings (`src/NzbDrone.Core/Indexers/BroadcastheNet/BroadcastheNetSettings.cs:22`), FileListSettings (`src/NzbDrone.Core/Indexers/FileList/FileListSettings.cs:23`), HDBitsSettings (`src/NzbDrone.Core/Indexers/HDBits/HDBitsSettings.cs:22`), IPTorrentsSettings (`src/NzbDrone.Core/Indexers/IPTorrents/IPTorrentsSettings.cs:29`), NyaaSettings (`src/NzbDrone.Core/Indexers/Nyaa/NyaaSettings.cs:23`), TorrentRssIndexerSettings (`src/NzbDrone.Core/Indexers/TorrentRss/TorrentRssIndexerSettings.cs:21`), and 2 more
- **IParseIndexerResponse** (`src/NzbDrone.Core/Indexers/IProcessIndexerResponse.cs:6`), 4 types: BroadcastheNetParser (`src/NzbDrone.Core/Indexers/BroadcastheNet/BroadcastheNetParser.cs:12`), FileListParser (`src/NzbDrone.Core/Indexers/FileList/FileListParser.cs:10`), HDBitsParser (`src/NzbDrone.Core/Indexers/HDBits/HDBitsParser.cs:11`), RssParser (`src/NzbDrone.Core/Indexers/RssParser.cs:20`)
- **IIndexerSettings** (`src/NzbDrone.Core/Indexers/IIndexerSettings.cs:6`), 3 types: FanzubSettings (`src/NzbDrone.Core/Indexers/Fanzub/FanzubSettings.cs:19`), ITorrentIndexerSettings (`src/NzbDrone.Core/Indexers/ITorrentIndexerSettings.cs:3`), NewznabSettings (`src/NzbDrone.Core/Indexers/Newznab/NewznabSettings.cs:52`)

## `frontend/src/Utilities/` · 74 files

## `src/NzbDrone.Core/DecisionEngine/` · 51 files

- **IDownloadDecisionEngineSpecification** (`src/NzbDrone.Core/DecisionEngine/Specifications/IDownloadDecisionEngineSpecification.cs:6`), 36 types: AcceptableSizeSpecification (`src/NzbDrone.Core/DecisionEngine/Specifications/AcceptableSizeSpecification.cs:11`), AlreadyImportedSpecification (`src/NzbDrone.Core/DecisionEngine/Specifications/AlreadyImportedSpecification.cs:12`), AnimeVersionUpgradeSpecification (`src/NzbDrone.Core/DecisionEngine/Specifications/AnimeVersionUpgradeSpecification.cs:12`), BlockedIndexerSpecification (`src/NzbDrone.Core/DecisionEngine/Specifications/BlockedIndexerSpecification.cs:12`), BlocklistSpecification (`src/NzbDrone.Core/DecisionEngine/Specifications/BlocklistSpecification.cs:8`), CustomFormatAllowedbyProfileSpecification (`src/NzbDrone.Core/DecisionEngine/Specifications/CustomFormatAllowedByProfileSpecification.cs:7`), and 30 more

## `src/NzbDrone.Core/Extras/` · 49 files

- **IProviderConfig** (`src/NzbDrone.Core/ThingiProvider/IProviderConfig.cs:5`), 10 types: DownloadClientSettingsBase<TSettings> (`src/NzbDrone.Core/Download/Clients/DownloadClientSettingsBase.cs:8`), KometaMetadataSettings (`src/NzbDrone.Core/Extras/Metadata/Consumers/Kometa/KometaMetadataSettings.cs:12`), PlexMetadataSettings (`src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadataSettings.cs:12`), RoksboxMetadataSettings (`src/NzbDrone.Core/Extras/Metadata/Consumers/Roksbox/RoksboxMetadataSettings.cs:12`), WdtvMetadataSettings (`src/NzbDrone.Core/Extras/Metadata/Consumers/Wdtv/WdtvMetadataSettings.cs:12`), XbmcMetadataSettings (`src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadataSettings.cs:12`), and 4 more
- **MetadataBase<TSettings>** (`src/NzbDrone.Core/Extras/Metadata/MetadataBase.cs:12`), 5 types: KometaMetadata (`src/NzbDrone.Core/Extras/Metadata/Consumers/Kometa/KometaMetadata.cs:15`), PlexMetadata (`src/NzbDrone.Core/Extras/Metadata/Consumers/Plex/PlexMetadata.cs:12`), RoksboxMetadata (`src/NzbDrone.Core/Extras/Metadata/Consumers/Roksbox/RoksboxMetadata.cs:19`), WdtvMetadata (`src/NzbDrone.Core/Extras/Metadata/Consumers/Wdtv/WdtvMetadata.cs:19`), XbmcMetadata (`src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadata.cs:23`)
- **IExtraFileRepository<TExtraFile>** (`src/NzbDrone.Core/Extras/Files/ExtraFileRepository.cs:8`), 4 types: ExtraFileRepository<TExtraFile> (`src/NzbDrone.Core/Extras/Files/ExtraFileRepository.cs:20`), IMetadataFileRepository (`src/NzbDrone.Core/Extras/Metadata/Files/MetadataFileRepository.cs:7`), IOtherExtraFileRepository (`src/NzbDrone.Core/Extras/Others/OtherExtraFileRepository.cs:7`), ISubtitleFileRepository (`src/NzbDrone.Core/Extras/Subtitles/SubtitleFileRepository.cs:7`)
- **IExtraFileService<TExtraFile>** (`src/NzbDrone.Core/Extras/Files/ExtraFileService.cs:16`), 4 types: ExtraFileService<TExtraFile> (`src/NzbDrone.Core/Extras/Files/ExtraFileService.cs:28`), IMetadataFileService (`src/NzbDrone.Core/Extras/Metadata/Files/MetadataFileService.cs:9`), IOtherExtraFileService (`src/NzbDrone.Core/Extras/Others/OtherExtraFileService.cs:9`), ISubtitleFileService (`src/NzbDrone.Core/Extras/Subtitles/SubtitleFileService.cs:9`)
- **ExtraFile** (`src/NzbDrone.Core/Extras/Files/ExtraFile.cs:6`), 3 types: MetadataFile (`src/NzbDrone.Core/Extras/Metadata/Files/MetadataFile.cs:5`), OtherExtraFile (`src/NzbDrone.Core/Extras/Others/OtherExtraFile.cs:5`), SubtitleFile (`src/NzbDrone.Core/Extras/Subtitles/SubtitleFile.cs:8`)
- **ExtraFileManager<TExtraFile>** (`src/NzbDrone.Core/Extras/Files/ExtraFileManager.cs:28`), 3 types: MetadataService (`src/NzbDrone.Core/Extras/Metadata/MetadataService.cs:20`), OtherExtraService (`src/NzbDrone.Core/Extras/Others/OtherExtraService.cs:16`), SubtitleService (`src/NzbDrone.Core/Extras/Subtitles/SubtitleService.cs:20`)
- **ExtraFileRepository<TExtraFile>** (`src/NzbDrone.Core/Extras/Files/ExtraFileRepository.cs:20`), 3 types: MetadataFileRepository (`src/NzbDrone.Core/Extras/Metadata/Files/MetadataFileRepository.cs:11`), OtherExtraFileRepository (`src/NzbDrone.Core/Extras/Others/OtherExtraFileRepository.cs:11`), SubtitleFileRepository (`src/NzbDrone.Core/Extras/Subtitles/SubtitleFileRepository.cs:11`)
- **ExtraFileService<TExtraFile>** (`src/NzbDrone.Core/Extras/Files/ExtraFileService.cs:28`), 3 types: MetadataFileService (`src/NzbDrone.Core/Extras/Metadata/Files/MetadataFileService.cs:13`), OtherExtraFileService (`src/NzbDrone.Core/Extras/Others/OtherExtraFileService.cs:13`), SubtitleFileService (`src/NzbDrone.Core/Extras/Subtitles/SubtitleFileService.cs:13`)
- **ImportExistingExtraFilesBase<TExtraFile>** (`src/NzbDrone.Core/Extras/ImportExistingExtraFilesBase.cs:11`), 3 types: ExistingMetadataImporter (`src/NzbDrone.Core/Extras/Metadata/ExistingMetadataImporter.cs:15`), ExistingOtherExtraImporter (`src/NzbDrone.Core/Extras/Others/ExistingOtherExtraImporter.cs:13`), ExistingSubtitleImporter (`src/NzbDrone.Core/Extras/Subtitles/ExistingSubtitleImporter.cs:14`)

## `src/NzbDrone.Core/Tv/` · 43 files

- **IEmbeddedDocument** (`src/NzbDrone.Core/Datastore/IEmbeddedDocument.cs:3`), 11 types: Language (`src/NzbDrone.Core/Languages/Language.cs:8`), MediaCover (`src/NzbDrone.Core/MediaCover/MediaCover.cs:16`), MediaInfoModel (`src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs:9`), ProfileFormatItem (`src/NzbDrone.Core/Profiles/ProfileFormatItem.cs:6`), QualityProfileQualityItem (`src/NzbDrone.Core/Profiles/Qualities/QualityProfileQualityItem.cs:10`), Quality (`src/NzbDrone.Core/Qualities/Quality.cs:8`), and 5 more

## `src/NzbDrone.Core/HealthCheck/` · 39 files

- **HealthCheckBase** (`src/NzbDrone.Core/HealthCheck/HealthCheckBase.cs:5`), 28 types: ApiKeyValidationCheck (`src/NzbDrone.Core/HealthCheck/Checks/ApiKeyValidationCheck.cs:10`), AppDataLocationCheck (`src/NzbDrone.Core/HealthCheck/Checks/AppDataLocationCheck.cs:7`), DownloadClientCheck (`src/NzbDrone.Core/HealthCheck/Checks/DownloadClientCheck.cs:11`), DownloadClientRemovesCompletedDownloadsCheck (`src/NzbDrone.Core/HealthCheck/Checks/DownloadClientRemovesCompletedDownloadsCheck.cs:14`), DownloadClientRootFolderCheck (`src/NzbDrone.Core/HealthCheck/Checks/DownloadClientRootFolderCheck.cs:17`), DownloadClientSortingCheck (`src/NzbDrone.Core/HealthCheck/Checks/DownloadClientSortingCheck.cs:15`), and 22 more
- **IProvideHealthCheck** (`src/NzbDrone.Core/HealthCheck/IProvideHealthCheck.cs:3`), 5 types: DownloadClientRemovesCompletedDownloadsCheck (`src/NzbDrone.Core/HealthCheck/Checks/DownloadClientRemovesCompletedDownloadsCheck.cs:14`), DownloadClientRootFolderCheck (`src/NzbDrone.Core/HealthCheck/Checks/DownloadClientRootFolderCheck.cs:17`), DownloadClientSortingCheck (`src/NzbDrone.Core/HealthCheck/Checks/DownloadClientSortingCheck.cs:15`), RemotePathMappingCheck (`src/NzbDrone.Core/HealthCheck/Checks/RemotePathMappingCheck.cs:21`), HealthCheckBase (`src/NzbDrone.Core/HealthCheck/HealthCheckBase.cs:5`)

## `frontend/src/typings/` · 37 files

- **ModelBase** (`frontend/src/App/ModelBase.ts:1`), 16 types: ParseModel (`frontend/src/App/State/ParseAppState.ts:42`), Tag (`frontend/src/App/State/TagsAppState.ts:7`), TagDetail (`frontend/src/App/State/TagsAppState.ts:11`), Command (`frontend/src/Commands/Command.ts:33`), Episode (`frontend/src/Episode/Episode.ts:4`), EpisodeFile (`frontend/src/EpisodeFile/EpisodeFile.ts:8`), and 10 more
- **Provider** (`frontend/src/typings/Provider.ts:10`), 5 types: DownloadClient (`frontend/src/typings/DownloadClient.ts:5`), ImportList (`frontend/src/typings/ImportList.ts:3`), Indexer (`frontend/src/typings/Indexer.ts:3`), Metadata (`frontend/src/typings/Metadata.ts:3`), Notification (`frontend/src/typings/Notification.ts:3`)
- **InputChanged** (`frontend/src/typings/inputs.ts:1`), 3 types: CheckInputChanged (`frontend/src/typings/inputs.ts:8`), FileInputChanged (`frontend/src/typings/inputs.ts:12`), EnhancedSelectInputChanged (`frontend/src/typings/inputs.ts:16`)

## `frontend/src/App/` · 34 files

- **AppSectionState** (`frontend/src/App/State/AppSectionState.ts:76`), 21 types: BlocklistAppState (`frontend/src/App/State/BlocklistAppState.ts:8`), CalendarAppState (`frontend/src/App/State/CalendarAppState.ts:17`), CustomFiltersAppState (`frontend/src/App/State/CustomFiltersAppState.ts:6`), EpisodeFilesAppState (`frontend/src/App/State/EpisodeFilesAppState.ts:6`), HistoryAppState (`frontend/src/App/State/HistoryAppState.ts:8`), InteractiveImportAppState (`frontend/src/App/State/InteractiveImportAppState.ts:14`), and 15 more
- **AppSectionDeleteState** (`frontend/src/App/State/AppSectionState.ts:16`), 13 types: AppSectionProviderState (`frontend/src/App/State/AppSectionState.ts:66`), CustomFiltersAppState (`frontend/src/App/State/CustomFiltersAppState.ts:6`), EpisodeFilesAppState (`frontend/src/App/State/EpisodeFilesAppState.ts:6`), RootFolderAppState (`frontend/src/App/State/RootFolderAppState.ts:7`), SeriesAppState (`frontend/src/App/State/SeriesAppState.ts:53`), DownloadClientAppState (`frontend/src/App/State/SettingsAppState.ts:25`), and 7 more
- **AppSectionSaveState** (`frontend/src/App/State/AppSectionState.ts:21`), 13 types: AppSectionProviderState (`frontend/src/App/State/AppSectionState.ts:66`), RootFolderAppState (`frontend/src/App/State/RootFolderAppState.ts:7`), SeriesAppState (`frontend/src/App/State/SeriesAppState.ts:53`), DownloadClientAppState (`frontend/src/App/State/SettingsAppState.ts:25`), GeneralAppState (`frontend/src/App/State/SettingsAppState.ts:32`), NamingAppState (`frontend/src/App/State/SettingsAppState.ts:36`), and 7 more
- **AppSectionFilterState** (`frontend/src/App/State/AppSectionState.ts:36`), 5 types: BlocklistAppState (`frontend/src/App/State/BlocklistAppState.ts:8`), CalendarAppState (`frontend/src/App/State/CalendarAppState.ts:17`), HistoryAppState (`frontend/src/App/State/HistoryAppState.ts:8`), QueuePagedAppState (`frontend/src/App/State/QueueAppState.ts:24`), ReleasesAppState (`frontend/src/App/State/ReleasesAppState.ts:6`)
- **PagedAppSectionState** (`frontend/src/App/State/AppSectionState.ts:26`), 4 types: BlocklistAppState (`frontend/src/App/State/BlocklistAppState.ts:8`), HistoryAppState (`frontend/src/App/State/HistoryAppState.ts:8`), QueuePagedAppState (`frontend/src/App/State/QueueAppState.ts:24`), ImportListExclusionsSettingsAppState (`frontend/src/App/State/SettingsAppState.ts:77`)
- **AppSectionItemState** (`frontend/src/App/State/AppSectionState.ts:58`), 3 types: GeneralAppState (`frontend/src/App/State/SettingsAppState.ts:32`), NamingAppState (`frontend/src/App/State/SettingsAppState.ts:36`), ImportListOptionsSettingsAppState (`frontend/src/App/State/SettingsAppState.ts:73`)
- **TableAppSectionState** (`frontend/src/App/State/AppSectionState.ts:32`), 3 types: BlocklistAppState (`frontend/src/App/State/BlocklistAppState.ts:8`), HistoryAppState (`frontend/src/App/State/HistoryAppState.ts:8`), QueuePagedAppState (`frontend/src/App/State/QueueAppState.ts:24`)

## `frontend/src/System/` · 34 files

## `src/NzbDrone.Core/Housekeeping/` · 31 files

- **IHousekeepingTask** (`src/NzbDrone.Core/Housekeeping/IHousekeepingTask.cs:3`), 27 types: CleanupAbsolutePathMetadataFiles (`src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupAbsolutePathMetadataFiles.cs:6`), CleanupAdditionalNamingSpecs (`src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupAdditionalNamingSpecs.cs:6`), CleanupAdditionalUsers (`src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupAdditionalUsers.cs:6`), CleanupCommandQueue (`src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupCommandQueue.cs:5`), CleanupDownloadClientUnavailablePendingReleases (`src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupDownloadClientUnavailablePendingReleases.cs:8`), CleanupDuplicateMetadataFiles (`src/NzbDrone.Core/Housekeeping/Housekeepers/CleanupDuplicateMetadataFiles.cs:6`), and 21 more
- **FixFutureProviderStatusTimes<TModel>** (`src/NzbDrone.Core/Housekeeping/Housekeepers/FixFutureProviderStatusTimes.cs:8`), 4 types: FixFutureDownloadClientStatusTimes (`src/NzbDrone.Core/Housekeeping/Housekeepers/FixFutureDownloadClientStatusTimes.cs:5`), FixFutureImportListStatusTimes (`src/NzbDrone.Core/Housekeeping/Housekeepers/FixFutureImportListStatusTimes.cs:5`), FixFutureIndexerStatusTimes (`src/NzbDrone.Core/Housekeeping/Housekeepers/FixFutureIndexerStatusTimes.cs:5`), FixFutureNotificationStatusTimes (`src/NzbDrone.Core/Housekeeping/Housekeepers/FixFutureNotificationStatusTimes.cs:5`)

## `frontend/src/InteractiveImport/` · 30 files

## `src/NzbDrone.Core/Messaging/` · 29 files

## `frontend/src/Helpers/` · 28 files

## `frontend/src/AddSeries/` · 27 files

## `frontend/src/Episode/` · 27 files

## `src/NzbDrone.Common/Http/` · 27 files

## `src/NzbDrone.Core/Validation/` · 25 files

## `frontend/src/Calendar/` · 23 files

## `src/NzbDrone.Core/Parser/` · 23 files

## `frontend/src/Activity/` · 22 files

## `src/NzbDrone.Core/IndexerSearch/` · 20 files

- **SearchCriteriaBase** (`src/NzbDrone.Core/IndexerSearch/Definitions/SearchCriteriaBase.cs:11`), 7 types: AnimeEpisodeSearchCriteria (`src/NzbDrone.Core/IndexerSearch/Definitions/AnimeEpisodeSearchCriteria.cs:3`), AnimeSeasonSearchCriteria (`src/NzbDrone.Core/IndexerSearch/Definitions/AnimeSeasonSearchCriteria.cs:3`), DailyEpisodeSearchCriteria (`src/NzbDrone.Core/IndexerSearch/Definitions/DailyEpisodeSearchCriteria.cs:5`), DailySeasonSearchCriteria (`src/NzbDrone.Core/IndexerSearch/Definitions/DailySeasonSearchCriteria.cs:3`), SeasonSearchCriteria (`src/NzbDrone.Core/IndexerSearch/Definitions/SeasonSearchCriteria.cs:3`), SingleEpisodeSearchCriteria (`src/NzbDrone.Core/IndexerSearch/Definitions/SingleEpisodeSearchCriteria.cs:3`), and 1 more

## `src/NzbDrone.Core/Update/` · 20 files

## `src/NzbDrone.Common/EnsureThat/` · 19 files

## `src/NzbDrone.Core/CustomFormats/` · 19 files

- **CustomFormatSpecificationBase** (`src/NzbDrone.Core/CustomFormats/Specifications/CustomFormatSpecificationBase.cs:5`), 7 types: IndexerFlagSpecification (`src/NzbDrone.Core/CustomFormats/Specifications/IndexerFlagSpecification.cs:24`), LanguageSpecification (`src/NzbDrone.Core/CustomFormats/Specifications/LanguageSpecification.cs:23`), RegexSpecificationBase (`src/NzbDrone.Core/CustomFormats/Specifications/RegexSpecificationBase.cs:17`), ReleaseTypeSpecification (`src/NzbDrone.Core/CustomFormats/Specifications/ReleaseTypeSpecification.cs:23`), ResolutionSpecification (`src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs:16`), SizeSpecification (`src/NzbDrone.Core/CustomFormats/Specifications/SizeSpecification.cs:17`), and 1 more

## `src/NzbDrone.Core/Profiles/` · 19 files

- **IBasicRepository<TModel>** (`src/NzbDrone.Core/Datastore/BasicRepository.cs:14`), 32 types: IUserRepository (`src/NzbDrone.Core/Authentication/UserRepository.cs:8`), IAutoTaggingRepository (`src/NzbDrone.Core/AutoTagging/AutoTaggingRepository.cs:6`), IBlocklistRepository (`src/NzbDrone.Core/Blocklisting/BlocklistRepository.cs:8`), IConfigRepository (`src/NzbDrone.Core/Configuration/ConfigRepository.cs:7`), ICustomFilterRepository (`src/NzbDrone.Core/CustomFilters/CustomFilterRepository.cs:6`), ICustomFormatRepository (`src/NzbDrone.Core/CustomFormats/CustomFormatRepository.cs:6`), and 26 more
- **BasicRepository<TModel>** (`src/NzbDrone.Core/Datastore/BasicRepository.cs:40`), 31 types: UserRepository (`src/NzbDrone.Core/Authentication/UserRepository.cs:14`), AutoTaggingRepository (`src/NzbDrone.Core/AutoTagging/AutoTaggingRepository.cs:10`), BlocklistRepository (`src/NzbDrone.Core/Blocklisting/BlocklistRepository.cs:16`), ConfigRepository (`src/NzbDrone.Core/Configuration/ConfigRepository.cs:13`), CustomFilterRepository (`src/NzbDrone.Core/CustomFilters/CustomFilterRepository.cs:10`), CustomFormatRepository (`src/NzbDrone.Core/CustomFormats/CustomFormatRepository.cs:10`), and 25 more

## `src/Sonarr.Http/Frontend/` · 19 files

- **StaticResourceMapperBase** (`src/Sonarr.Http/Frontend/Mappers/StaticResourceMapperBase.cs:14`), 9 types: BackupFileMapper (`src/Sonarr.Http/Frontend/Mappers/BackupFileMapper.cs:8`), FaviconMapper (`src/Sonarr.Http/Frontend/Mappers/FaviconMapper.cs:9`), HtmlMapperBase (`src/Sonarr.Http/Frontend/Mappers/HtmlMapperBase.cs:10`), LogFileMapper (`src/Sonarr.Http/Frontend/Mappers/LogFileMapper.cs:9`), MediaCoverMapper (`src/Sonarr.Http/Frontend/Mappers/MediaCoverMapper.cs:11`), RobotsTxtMapper (`src/Sonarr.Http/Frontend/Mappers/RobotsTxtMapper.cs:9`), and 3 more

## `src/NzbDrone.Common/Disk/` · 18 files

- **IMount** (`src/NzbDrone.Common/Disk/IMount.cs:5`), 3 types: DriveInfoMount (`src/NzbDrone.Common/Disk/DriveInfoMount.cs:6`), ProcMount (`src/NzbDrone.Mono/Disk/ProcMount.cs:8`), FolderMount (`src/NzbDrone.Windows/Disk/FolderMount.cs:6`)

## `src/NzbDrone.Common/Extensions/` · 18 files

## `src/NzbDrone.Core/DataAugmentation/` · 18 files

## `src/NzbDrone.Core/ThingiProvider/` · 18 files

## `src/NzbDrone.Core/AutoTagging/` · 17 files

- **AutoTaggingSpecificationBase** (`src/NzbDrone.Core/AutoTagging/Specifications/AutoTagSpecificationBase.cs:6`), 9 types: GenreSpecification (`src/NzbDrone.Core/AutoTagging/Specifications/GenreSpecification.cs:19`), MonitoredSpecification (`src/NzbDrone.Core/AutoTagging/Specifications/MonitoredSpecification.cs:11`), OriginalLanguageSpecification (`src/NzbDrone.Core/AutoTagging/Specifications/OriginalLanguageSpecification.cs:17`), QualityProfileSpecification (`src/NzbDrone.Core/AutoTagging/Specifications/QualityProfileSpecification.cs:16`), RootFolderSpecification (`src/NzbDrone.Core/AutoTagging/Specifications/RootFolderSpecification.cs:18`), SeriesTypeSpecification (`src/NzbDrone.Core/AutoTagging/Specifications/SeriesTypeSpecification.cs:16`), and 3 more

Not listed: 50 smaller folders holding 15 families.

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "$id": "urn:stangent:schema:skill-learner-output:v1",
  "title": "What stangent-skill-learner returns (D439)",
  "description": "Skills learned from the repo's own code, one per area: each a folder name, a description saying when it applies, and up to 5 rules, every rule citing at least 2 real lines (path:line and the line's text). Code checks every citation at the commit the run was prepared on and drops a rule with any that fails.",
  "type": "object",
  "required": ["skills"],
  "additionalProperties": false,
  "properties": {
    "skills": {
      "type": "array",
      "maxItems": 8,
      "items": {
        "type": "object",
        "required": ["folder", "description", "rules"],
        "additionalProperties": false,
        "properties": {
          "folder": { "description": "The skill's folder under .claude/skills/: lower-case words joined by hyphens (notifications, custom-formats), at most 40 characters.", "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{1,39}$" },
          "description": { "description": "When the skill applies, starting with \"Use when changing\" and naming the folders it covers, then its topics in a few words. At most 300 characters.", "type": "string", "minLength": 1, "maxLength": 400 },
          "rules": {
            "type": "array",
            "minItems": 1,
            "maxItems": 5,
            "items": {
              "type": "object",
              "required": ["rule", "cites"],
              "additionalProperties": false,
              "properties": {
                "rule": { "description": "One rule of this repo, as an instruction to someone about to change code here: what the code does consistently and what a change must keep doing. At most 500 characters, no line breaks.", "type": "string", "minLength": 1, "maxLength": 600 },
                "cites": {
                  "type": "array",
                  "minItems": 2,
                  "maxItems": 4,
                  "items": {
                    "type": "object",
                    "required": ["at", "quote"],
                    "additionalProperties": false,
                    "properties": {
                      "at": { "description": "path:line, the path from the repo root as Glob shows it, the line number as Read shows it.", "type": "string", "pattern": "^[^:\\s][^:]*:[0-9]+$" },
                      "quote": { "description": "That line's text, copied exactly (leading spaces may go), at least 12 characters of it.", "type": "string", "minLength": 1, "maxLength": 300 }
                    }
                  }
                }
              }
            }
          }
        }
      }
    }
  }
}
```
