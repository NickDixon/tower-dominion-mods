# Nexus Mods page

The first upload has to be done by hand. Later releases can upload themselves.

## First upload

1. On the Tower Dominion page, choose **Upload a mod**.
2. Use `summary.txt` for the brief overview and paste `description.bbcode` into the description.
3. Tag it as AI-generated, and say in the permissions section that the money mod is based on another author's Increase Money mod, used with permission.
4. List MelonLoader and BepInEx 6 as off-site requirements.
5. Add at least one screenshot, then upload the three zips as main files.

## Automatic uploads

Add the secret and variables listed at the top of `.github/workflows/nexus-upload.yml` to the GitHub repo. Publishing a GitHub release then uploads its zips. Until then, the workflow does nothing.
