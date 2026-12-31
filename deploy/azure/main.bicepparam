// Values that identify a person or a deploy come from environment variables, so none lives in the repository. The
// variables are listed in docs/azure.md.
using 'main.bicep'

param operatorObjectId = readEnvironmentVariable('AZURE_OPERATOR_OBJECT_ID')
param operatorLogin = readEnvironmentVariable('AZURE_OPERATOR_LOGIN')
param imageRepositoryPrefix = readEnvironmentVariable('IMAGE_REPOSITORY_PREFIX')
param imageTag = readEnvironmentVariable('IMAGE_TAG')
param discordGuildId = readEnvironmentVariable('DISCORD_GUILD_ID')
param deployApps = bool(readEnvironmentVariable('DEPLOY_APPS', 'true'))
