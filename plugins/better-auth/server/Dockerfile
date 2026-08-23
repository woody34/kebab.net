FROM node:22-alpine
RUN apk add --no-cache python3 make g++
WORKDIR /app
COPY package.json ./
RUN npm install --omit=dev
COPY src ./src
ENV PORT=3301
EXPOSE 3301
VOLUME ["/data"]
CMD ["node", "src/index.mjs"]
