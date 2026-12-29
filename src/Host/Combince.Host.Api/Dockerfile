FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080
# ffmpeg: video süre/boyut okuma, faststart düzenleme ve kapak görseli; libfontconfig: SkiaSharp
USER root
RUN apt-get update && apt-get install -y --no-install-recommends ffmpeg libfontconfig1 && rm -rf /var/lib/apt/lists/*
RUN mkdir -p /app/media && chown -R $APP_UID /app/media
USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy all project files keeping folder structure to allow cached restore
COPY ["src/Host/Combince.Host.Api/Combince.Host.Api.csproj", "src/Host/Combince.Host.Api/"]
COPY ["src/Shared/Combince.Shared.Core/Combince.Shared.Core.csproj", "src/Shared/Combince.Shared.Core/"]
COPY ["src/Shared/Combince.Shared.Infrastructure/Combince.Shared.Infrastructure.csproj", "src/Shared/Combince.Shared.Infrastructure/"]

# Modules
COPY ["src/Modules/Users/Combince.Modules.Users.Core/Combince.Modules.Users.Core.csproj", "src/Modules/Users/Combince.Modules.Users.Core/"]
COPY ["src/Modules/Users/Combince.Modules.Users.Infrastructure/Combince.Modules.Users.Infrastructure.csproj", "src/Modules/Users/Combince.Modules.Users.Infrastructure/"]

COPY ["src/Modules/Posts/Combince.Modules.Posts.Core/Combince.Modules.Posts.Core.csproj", "src/Modules/Posts/Combince.Modules.Posts.Core/"]
COPY ["src/Modules/Posts/Combince.Modules.Posts.Infrastructure/Combince.Modules.Posts.Infrastructure.csproj", "src/Modules/Posts/Combince.Modules.Posts.Infrastructure/"]

COPY ["src/Modules/PostComments/Combince.Modules.PostComments.Core/Combince.Modules.PostComments.Core.csproj", "src/Modules/PostComments/Combince.Modules.PostComments.Core/"]
COPY ["src/Modules/PostComments/Combince.Modules.Posts.Infrastructure/Combince.Modules.PostComments.Infrastructure.csproj", "src/Modules/PostComments/Combince.Modules.Posts.Infrastructure/"]

COPY ["src/Modules/Ratings/Combince.Modules.Ratings.Core/Combince.Modules.Ratings.Core.csproj", "src/Modules/Ratings/Combince.Modules.Ratings.Core/"]
COPY ["src/Modules/Ratings/Combince.Modules.Ratings.Infrastructure/Combince.Modules.Ratings.Infrastructure.csproj", "src/Modules/Ratings/Combince.Modules.Ratings.Infrastructure/"]

COPY ["src/Modules/Social/Combince.Modules.Social.Core/Combince.Modules.Social.Core.csproj", "src/Modules/Social/Combince.Modules.Social.Core/"]
COPY ["src/Modules/Social/Combince.Modules.Social.Infrastructure/Combince.Modules.Social.Infrastructure.csproj", "src/Modules/Social/Combince.Modules.Social.Infrastructure/"]

COPY ["src/Modules/Interactions/Combince.Modules.Interactions.Core/Combince.Modules.Interactions.Core.csproj", "src/Modules/Interactions/Combince.Modules.Interactions.Core/"]
COPY ["src/Modules/Interactions/Combince.Modules.Interactions.Infrastructure/Combince.Modules.Interactions.Infrastructure.csproj", "src/Modules/Interactions/Combince.Modules.Interactions.Infrastructure/"]

# Restore dependencies for Host API
RUN dotnet restore "src/Host/Combince.Host.Api/Combince.Host.Api.csproj"

# Copy the rest of the source code
COPY . .

# Görsel denetim modeli (git'te yok): indir ve doğrula; derleme ml/ altına kopyalar
RUN mkdir -p models/nsfw && [ -f models/nsfw/nsfw-vit-int8.onnx ] || ( \
    curl -fsSL -o models/nsfw/nsfw-vit-int8.onnx https://huggingface.co/onnx-community/nsfw_image_detection-ONNX/resolve/main/onnx/model_quantized.onnx && \
    echo "d9afb1e057104e6cc8616d174f0f6a8b8b0389c839eea7d5efa4bdf1a77efd27  models/nsfw/nsfw-vit-int8.onnx" | sha256sum -c - )

# Build Host API
WORKDIR "/src/src/Host/Combince.Host.Api"
RUN dotnet build "Combince.Host.Api.csproj" -c Debug -o /app/build

FROM build AS publish
RUN dotnet publish "Combince.Host.Api.csproj" -c Debug -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Combince.Host.Api.dll"]
