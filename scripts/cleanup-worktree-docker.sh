#!/bin/bash
# cleanup-worktree-docker.sh
# Cleans up Docker resources for a specific worktree
# Usage: ./scripts/cleanup-worktree-docker.sh [worktree-name]

set -e

RED='\033[0;31m'
GREEN='\033[0;32m'
NC='\033[0m'

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(dirname "$SCRIPT_DIR")"

# Get worktree name from argument or current directory
if [ -n "$1" ]; then
    WORKTREE_SLUG=$(echo "$1" | tr '[:upper:]' '[:lower:]' | sed 's/[^a-z0-9]/-/g' | sed 's/-\+/-/g' | sed 's/^-\+//;s/-\+$//')
else
    WORKTREE_NAME=$(basename "$PROJECT_ROOT")
    WORKTREE_SLUG=$(echo "$WORKTREE_NAME" | tr '[:upper:]' '[:lower:]' | sed 's/[^a-z0-9]/-/g' | sed 's/-\+/-/g' | sed 's/^-\+//;s/-\+$//')
fi

PROJECT_NAME="arggonstores-$WORKTREE_SLUG"

echo "Cleaning up Docker resources for worktree: $WORKTREE_SLUG"
echo "Project name: $PROJECT_NAME"

# Check if any containers exist
if docker compose -p "$PROJECT_NAME" ps -q 2>/dev/null | grep -q .; then
    echo "Stopping and removing containers..."
    docker compose -p "$PROJECT_NAME" down -v --remove-orphans
    echo -e "${GREEN}✓ Cleanup complete${NC}"
else
    echo "No running containers found for this worktree."
fi

# Optionally remove dangling volumes (uncomment if needed)
# docker volume rm "${PROJECT_NAME}_postgres_data" 2>/dev/null || true

echo ""
echo "To remove this worktree entirely:"
echo "  git worktree remove /path/to/worktree"
