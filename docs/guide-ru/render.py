"""Renders the guide page to one tall PNG (1600 px wide) with headless Chrome via Playwright.

Usage: python3 render.py <page.html> <out.png>
Chrome: $CHROME, else /usr/bin/google-chrome.
"""
import os
import sys

from playwright.sync_api import sync_playwright

page_path, out_path = os.path.abspath(sys.argv[1]), os.path.abspath(sys.argv[2])
chrome = os.environ.get("CHROME", "/usr/bin/google-chrome")
with sync_playwright() as p:
    browser = p.chromium.launch(executable_path=chrome)
    page = browser.new_page(viewport={"width": 1600, "height": 900}, device_scale_factor=1)
    page.goto("file://" + page_path)
    page.wait_for_timeout(500)
    page.screenshot(path=out_path, full_page=True)
    browser.close()
