# DressTrack authenticated DAST (buyer1)

ZAP by [Checkmarx](https://checkmarx.com/).


## Summary of Alerts

| Risk Level | Number of Alerts |
| --- | --- |
| High | 0 |
| Medium | 0 |
| Low | 0 |
| Informational | 1 |




## Insights

| Level | Reason | Site | Description | Statistic |
| --- | --- | --- | --- | --- |
| Low | Warning |  | ZAP errors logged - see the zap.log file for details | 10    |
| Info | Informational |  | Percentage of network failures | 52 % |
| Info | Informational | http://api:8080 | Percentage of responses with status code 2xx | 50 % |
| Info | Informational | http://api:8080 | Percentage of responses with status code 4xx | 50 % |
| Info | Informational | http://api:8080 | Percentage of endpoints with content type application/json | 20 % |
| Info | Informational | http://api:8080 | Percentage of endpoints with content type application/problem+json | 20 % |
| Info | Informational | http://api:8080 | Percentage of endpoints with content type text/plain | 20 % |
| Info | Informational | http://api:8080 | Percentage of endpoints with method GET | 80 % |
| Info | Informational | http://api:8080 | Percentage of endpoints with method POST | 20 % |
| Info | Informational | http://api:8080 | Count of total endpoints | 5    |







## Alerts

| Name | Risk Level | Number of Instances |
| --- | --- | --- |
| Authentication Request Identified | Informational | 1 |




## Alert Detail



### [ Authentication Request Identified ](https://www.zaproxy.org/docs/alerts/10111/)



##### Informational (High)

### Description

The given request has been identified as an authentication request. The 'Other Info' field contains a set of key=value lines which identify any relevant fields. If the request is in a context which has an Authentication Method set to "Auto-Detect" then this rule will change the authentication to match the request identified.

* URL: http://api:8080/auth/login
  * Node Name: `http://api:8080/auth/login ()({login,password})`
  * Method: `POST`
  * Parameter: `login`
  * Attack: ``
  * Evidence: `password`
  * Other Info: `userParam=login
userValue=zap-unknown-user
passwordParam=password`


Instances: 1

### Solution

This is an informational alert rather than a vulnerability and so there is nothing to fix.

### Reference


* [ https://www.zaproxy.org/docs/desktop/addons/authentication-helper/auth-req-id/ ](https://www.zaproxy.org/docs/desktop/addons/authentication-helper/auth-req-id/)



#### Source ID: 3


