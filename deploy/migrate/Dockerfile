# The migrations bundle as an image, for the Azure migration job (ADR 0019). It only packages: the bundle is built
# beforehand, from the same commit as the processes' images, and is the build context (README, "Migrations image").
#
# The worker's base: the bundle depends on the .NET runtime, and the layers shared with the worker's image are pulled
# once. Chiseled: no shell, non-root.
FROM mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled-extra

WORKDIR /app
COPY efbundle .

# The connection string comes from ConnectionStrings__ArticleMonitor, read through the worker's configuration.
ENTRYPOINT ["./efbundle"]
