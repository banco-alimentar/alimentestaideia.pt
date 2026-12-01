#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
selection="${1:-}"
if [[ $# -gt 0 ]]; then
    shift
fi
start_mailpit=false
mailpit_pid=""
mailpit_log=""

case "$selection" in
    local)
        export SeleniumTest__Target=Local
        export SeleniumTest__Local__SelfContained="${SeleniumTest__Local__SelfContained:-true}"
        test_filter='Category=Referral|Category=LocalEmail'
        start_mailpit=true
        case "$SeleniumTest__Local__SelfContained" in
            [Tt][Rr][Uu][Ee]) test_filter+='|Category=LocalBrowser' ;;
        esac
        ;;
    local-email)
        export SeleniumTest__Target=Local
        export SeleniumTest__Local__SelfContained="${SeleniumTest__Local__SelfContained:-true}"
        test_filter='Category=LocalEmail'
        start_mailpit=true
        ;;
    developer)
        export SeleniumTest__Target=Developer
        test_filter='Category=Referral|Category=LivePayment'
        ;;
    offline)
        test_filter='Category=Offline'
        ;;
    *)
        echo 'Usage: bash scripts/test-selenium.sh {local|local-email|developer|offline} [dotnet test options]' >&2
        exit 2
        ;;
esac

# Prevent a second filter from accidentally including live payment or email-only cases.
for argument in "$@"; do
    case "$argument" in
        --filter|--filter=*|--settings|--settings=*|-s|-s:*)
            echo 'This runner owns its test selection; use dotnet test directly for custom filters/settings.' >&2
            exit 2
            ;;
    esac
done

mailpit_is_ready() {
    curl --fail --silent --show-error --max-time 1 \
        "$mailpit_api_url/api/v1/search?query=to%3Aselenium-probe%40example.test&start=0&limit=1" \
        >/dev/null 2>&1
}

cleanup() {
    local exit_code=$?
    trap - EXIT INT TERM
    if [[ -n "$mailpit_pid" ]]; then
        echo "Stopping the Mailpit process started by this test run..."
        kill "$mailpit_pid" 2>/dev/null || true
        wait "$mailpit_pid" 2>/dev/null || true
    fi
    if [[ -n "$mailpit_log" ]]; then
        rm -f "$mailpit_log"
    fi
    exit "$exit_code"
}

trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

list_tests=false
for argument in "$@"; do
    if [[ "$argument" == "--list-tests" ]]; then
        list_tests=true
        break
    fi
done

if [[ "$start_mailpit" == true && "$list_tests" == false ]]; then
    mailpit_base_url="${SeleniumTest__Local__MailpitBaseUrl:-http://127.0.0.1:8025}"
    mailpit_smtp_port="${SeleniumTest__Local__MailpitSmtpPort:-1025}"
    if [[ "$mailpit_base_url" =~ ^http://(127\.0\.0\.1|localhost|\[::1\])(:([0-9]{1,5}))?/?$ ]]; then
        mailpit_host="${BASH_REMATCH[1]}"
        mailpit_http_port="${BASH_REMATCH[3]:-80}"
    else
        echo "Selenium Mailpit must use a loopback HTTP URL; got '$mailpit_base_url'." >&2
        exit 2
    fi

    if ! command -v curl >/dev/null 2>&1; then
        echo "The local Selenium runner needs curl to check Mailpit's API." >&2
        exit 1
    fi

    if [[ ! "$mailpit_http_port" =~ ^[0-9]+$ || ! "$mailpit_smtp_port" =~ ^[0-9]+$ ]] \
        || (( 10#$mailpit_http_port < 1 || 10#$mailpit_http_port > 65535 \
            || 10#$mailpit_smtp_port < 1 || 10#$mailpit_smtp_port > 65535 )); then
        echo "Mailpit HTTP and SMTP ports must be between 1 and 65535." >&2
        exit 2
    fi

    export SeleniumTest__Local__MailpitSmtpPort="$mailpit_smtp_port"
    mailpit_api_url="http://$mailpit_host:$mailpit_http_port"
    if mailpit_is_ready; then
        echo "Reusing Mailpit at $mailpit_api_url; the existing process will be left running."
    else
        if ! command -v mailpit >/dev/null 2>&1; then
            echo "Mailpit is not responding at $mailpit_api_url and the 'mailpit' command is not installed." >&2
            echo "Install it with 'brew install mailpit' or start it manually, then rerun this command." >&2
            exit 1
        fi

        mailpit_log="$(mktemp "${TMPDIR:-/tmp}/selenium-mailpit.XXXXXX")"
        echo "Starting Mailpit on loopback ports $mailpit_http_port (HTTP) and $mailpit_smtp_port (SMTP)..."
        mailpit --listen "$mailpit_host:$mailpit_http_port" --smtp "127.0.0.1:$mailpit_smtp_port" >"$mailpit_log" 2>&1 &
        mailpit_pid=$!

        mailpit_ready=false
        for _ in {1..40}; do
            if mailpit_is_ready; then
                mailpit_ready=true
                break
            fi
            if ! kill -0 "$mailpit_pid" 2>/dev/null; then
                break
            fi
            sleep 0.5
        done

        if [[ "$mailpit_ready" != true ]]; then
            echo "Mailpit did not become ready at $mailpit_api_url. Startup output:" >&2
            cat "$mailpit_log" >&2
            exit 1
        fi
    fi
fi

dotnet test "$repo_root/BancoAlimentar.AlimentaEstaIdeia.Web.SeleniumUITest/BancoAlimentar.AlimentaEstaIdeia.Web.Selenium.UITest.csproj" \
    --configuration Release --filter "$test_filter" "$@"
